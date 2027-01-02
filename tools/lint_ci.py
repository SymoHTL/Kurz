#!/usr/bin/env python3
"""Unit facts of the six workflows and of the image the gates job runs in. A one-token YAML fact that nothing compiles gets a check here:
- all: actions pinned by commit SHA, the hosted runner named by its versioned label (the forge
  offers no digest for a hosted image), a timeout on every job, pip with
  --require-hashes, no job or step that may fail quietly (`continue-on-error`), no step-level `if`,
  no reusable-workflow job, no `strategy` but that of the job that runs the parts of the suite (a matrix
  gives a check other names than the one that the ruleset and the merge read), no job beside services, no job in a container but the jobs of gates.yml and the Linux
  build of release.yml in the image below, no `defaults` and no step with a shell or a working directory of its own, no expression inside a `run:` value (a value
  reaches a script through `env:`), a secret only as plain `secrets.<NAME>` in the `env:` of the
  job's last step, no key twice in one mapping, no job with permissions of its own but the one of release.yml that publishes;
- gates.yml: runs on a pull request's opening, every push to it, its reopening, its Ready and every edit
  of its title or description (PR_TYPES), and on pushes to main alone, with no path filter and no filter on pull_request; exactly four jobs:
  `self-tests`, whose last step replays the red proofs; `suite`, a matrix over exactly the parts of the
  compiler's suite that tools/compiler_gate.py names (PARTS), whose last step runs one of them and in which
  a red part ends no other; `speed`, whose last step holds the speed of the compiler written in Kurz against
  main's; and `gates`, the required check, which needs the three and runs however they
  ended, its `if` being exactly `always()` (a
  skipped job reports success to a required check), and reads what they ended with; a token that reads,
  the packages among it; no
  secret; each job runs in the repository's image, ghcr.io/symohtl/kurz-ci named by its digest, one for all four, and
  pulled with the job's own token, and installs no SDK of its own, the image's being the one
  compiler/global.json pins; the last step of `gates` runs the full gate runner, and the last step of each job
  carries nothing but its name, env and run.
  Not covered by any trigger: a review that posts its findings and a thread that is resolved start
  no run, so the `gates` check of a head is the verdict of the moment it ran (tools/pr_gates.py);
- review.yml: pull_request_target plus a manual dispatch; the job's `if` is the pinned rule: a
  dispatch on the default branch, or a pull request into the default branch that is no Draft,
  whose Ready event is not that of a head labelled `reviewed-<its sha>` (its review ran off the
  pipeline; every other head is reviewed by the run its event starts) and that comes from someone
  who may write here; the checkout names the default branch and never
  pull-request code; one review per pull request at a time, held on the job, so a run whose job is
  skipped cancels nothing; the job timeout equals the budget the script is told; the Claude CLI is
  pinned to an exact version and proven by running it; the one credential secret is read; the
  last step runs the reviewer and carries nothing but its name, env and run.
  A copy of review.yml on another branch can drop every one of these, and a dispatch on that branch
  runs the copy with this repository's token (HAZARD #11); the lint of that branch is its own copy;
- compiler-windows.yml: the events of gates.yml but an edit of the title or the description, which the job does
  not read, those four exactly (COMPILER_PR_TYPES), no filter; exactly two jobs, `windows`, a matrix over
  the parts as `suite` of gates.yml, on the versioned Windows label, and `compiler-windows`, which needs it, runs
  however it ended, its `if` being exactly `always()`, and is red but for a `success`; a token that reads and nothing more;
  no secret; one checkout that keeps no credential, one SDK step from compiler/global.json; one cache
  of LLVM's archive for Windows and after it one step that installs it, running exactly the pinned
  script, which checks the archive by its SHA-256 before it unpacks it into LLVM's installer
  directory, with the release in LLVM_VERSION, of the major the compiler pins (Clang.PinnedMajor in
  compiler/Kurz.Compiler/Build/Clang.cs), the hash in LLVM_SHA256, and the cache keyed by that
  release; the last step runs the compiler gate's call of the job's part and carries nothing but its name, env and
  run. Neither job is a required check of the ruleset;
- compiler-arm.yml: the facts of compiler-windows.yml, with its own job, `compiler-arm`, on the versioned
  label of the forge's Arm runner, ubuntu-24.04-arm; LLVM's archive for Linux on Arm, checked by its
  SHA-256 before it is unpacked into /usr/local by exactly the pinned script, the cache keyed by the
  release and that platform; the last step runs the compiler gate's Arm call, `--arm`, which runs the
  actors' and `naked` tests alone. The job is not a required check of the ruleset;
- image.yml: runs on a push that changes ci/Dockerfile or the workflow itself, on any branch, so that
  a pull request can name the image its own push built, and on a manual dispatch; exactly one job,
  `image`, with no `if`; a token that reads the code and writes the packages; one checkout that
  keeps no credential; the last step logs in with the job's token through standard input, builds
  ci/Dockerfile under the commit's sha, publishes it and prints its digest, and carries nothing but
  its name, env and run;
- release.yml: runs on a manual dispatch, which names the version, and on a pull request that changes the workflow or
  one of RELEASE_PATHS, which builds and tries the three files and publishes nothing; exactly five jobs: `ready`, whose last step refuses a release that
  may not go out and is told the event, the version, the ref and the commit of the run; one for each system that tools/release.py builds,
  which needs `ready`, runs that tool's call for its own system and hands exactly what the tool packed to the run, a missing file being an
  error, the Linux one in the image of gates.yml, the Arm and the Windows one with the SDK and the pinned LLVM of compiler-arm.yml and compiler-windows.yml;
  and `publish`, which needs all four, whose `if` is exactly that of a manual dispatch and carries no status function, so that a
  build that is red or was skipped skips it, and which alone holds a token that writes: the release, and GitHub's attestation
  of each archive; a token that reads everywhere else, and no secret;
- ci/Dockerfile: one FROM, its image named by its digest; the .NET SDK of compiler/global.json; each
  download checked before it is used, the LLVM key by its fingerprint, the SDK by its SHA-512 and gh
  by its SHA-256; clang, the tools and the runtimes of the LLVM major the file names, which is the
  major the compiler pins.
`--self-test` breaks each fact in the real files, one token at a time, and expects its error.
Each call alone: any other, `--help` among them, is refused with the usage and exit 2 before
anything is read (tools/calls.py)."""
import json
import os
import re
import sys
import tempfile

import yaml

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit  # noqa: E402
import calls  # noqa: E402
from compiler_gate import PARTS, job_lines  # noqa: E402  the one definition of the parts of the suite
from release import SYSTEMS  # noqa: E402  the one definition of the systems a release is built for

WORKFLOWS = ".github/workflows"
FILES = ["compiler-arm.yml", "compiler-windows.yml", "gates.yml", "image.yml", "release.yml", "review.yml"]
DOCKERFILE = "ci/Dockerfile"
CLANG_CS = "compiler/Kurz.Compiler/Build/Clang.cs"  # the one definition of the LLVM major the compiler accepts
PIN = re.compile(r"(?m)^\s*public const int PinnedMajor = (\d+);")
LLVM_ARCHIVE = "${{ runner.temp }}/llvm-archive"
LLVM_ENV = {"LLVM_VERSION", "LLVM_SHA256"}
LLVM_RUN = "\n".join([
    "$PSNativeCommandUseErrorActionPreference = $true",
    "$ProgressPreference = 'SilentlyContinue'",
    '$name = "clang+llvm-$env:LLVM_VERSION-x86_64-pc-windows-msvc.tar.zst"',
    "$archive = Join-Path $env:RUNNER_TEMP llvm-archive $name",
    "if (-not (Test-Path $archive)) {",
    "  New-Item -ItemType Directory -Force (Split-Path $archive) | Out-Null",
    '  Invoke-WebRequest "https://github.com/llvm/llvm-project/releases/download/llvmorg-$env:LLVM_VERSION/$name" -OutFile $archive',
    "}",
    'if ((Get-FileHash -Algorithm SHA256 $archive).Hash -ne $env:LLVM_SHA256) { throw "$name is not the archive LLVM_SHA256 pins" }',
    "$llvm = Join-Path $env:ProgramFiles LLVM",
    "if (Test-Path $llvm) { Remove-Item -Recurse -Force $llvm }",
    "New-Item -ItemType Directory $llvm | Out-Null",
    "$tar = Join-Path $env:RUNNER_TEMP llvm.tar",
    "zstd -d -q -f --long=31 $archive -o $tar",
    "tar -xf $tar -C $llvm --strip-components 1",
    "& (Join-Path $llvm bin clang.exe) --version",
])
ARM_RUNNER = "ubuntu-24.04-arm"
LLVM_ARM_RUN = "\n".join([
    "set -eu",
    'name="LLVM-$LLVM_VERSION-Linux-ARM64.tar.zst"',
    'archive="$RUNNER_TEMP/llvm-archive/$name"',
    'if [ ! -f "$archive" ]; then',
    '  mkdir -p "$RUNNER_TEMP/llvm-archive"',
    '  curl -fsSL -o "$archive" "https://github.com/llvm/llvm-project/releases/download/llvmorg-$LLVM_VERSION/$name"',
    "fi",
    'echo "$LLVM_SHA256  $archive" | sha256sum -c -',
    'zstd -d -q -f --long=31 "$archive" -o "$RUNNER_TEMP/llvm.tar"',
    'sudo tar -xf "$RUNNER_TEMP/llvm.tar" -C /usr/local --strip-components 1',
    "/usr/local/bin/clang --version",
])
GLOBAL_JSON = "compiler/global.json"
IMAGE = "ghcr.io/symohtl/kurz-ci"
IMAGE_CREDENTIALS = {"username": "${{ github.actor }}", "password": "${{ github.token }}"}
IMAGE_PATHS = [DOCKERFILE, WORKFLOWS + "/image.yml"]
LLVM_PACKAGES = ("clang-$LLVM_MAJOR", "llvm-$LLVM_MAJOR", "libclang-rt-$LLVM_MAJOR-dev", "lld-$LLVM_MAJOR")
IMAGE_ENV = {"GH_TOKEN": "${{ github.token }}", "ACTOR": "${{ github.actor }}", "SHA": "${{ github.sha }}"}
IMAGE_RUN = "\n".join([
    'printf \'%s\' "$GH_TOKEN" | docker login ghcr.io -u "$ACTOR" --password-stdin',
    'docker build -t "' + IMAGE + ':$SHA" ci',
    'docker push "' + IMAGE + ':$SHA"',
    'docker image inspect --format \'{{index .RepoDigests 0}}\' "' + IMAGE + ':$SHA"',
])
PR_TYPES = {"opened", "synchronize", "reopened", "ready_for_review", "edited"}
# The jobs that build and test the compiler read neither the title nor the description: an edit of either starts
# none of them (issue K787), and nothing else but these four starts a run of 45 minutes.
COMPILER_PR_TYPES = PR_TYPES - {"edited"}
REVIEW_TYPES = ["opened", "synchronize", "reopened", "ready_for_review"]
REVIEW_IF = ("(github.event_name == 'workflow_dispatch' && "
             "github.ref == format('refs/heads/{0}', github.event.repository.default_branch)) || "
             "(github.event_name == 'pull_request_target' && "
             "github.event.pull_request.base.ref == github.event.repository.default_branch && "
             "github.event.pull_request.draft == false && "
             "!(github.event.action == 'ready_for_review' && contains(github.event.pull_request.labels.*.name, format('reviewed-{0}', github.event.pull_request.head.sha))) && "
             "contains(fromJSON('[\"OWNER\",\"MEMBER\",\"COLLABORATOR\"]'), "
             "github.event.pull_request.author_association))")
REVIEW_GROUP = "review-${{ github.event.pull_request.number || inputs.pr }}"
REVIEW_REF = "${{ github.event.repository.default_branch }}"
REVIEW_PR = "${{ github.event.pull_request.number || inputs.pr }}"
REVIEW_SECRETS = {"CLAUDE_CODE_OAUTH_TOKEN"}
STEP_KEYS = {"name", "env", "run"}  # what the step that decides may carry
RELEASE_PATHS = [WORKFLOWS + "/release.yml", "tools/release.py", "compiler/kz/project.kz", "LICENSE"]
RELEASE_IF = "github.event_name == 'workflow_dispatch'"
RELEASE_GRANT = {"contents": "write", "id-token": "write", "attestations": "write"}
RELEASE_READY_ENV = {"GH_TOKEN": "${{ github.token }}", "EVENT": "${{ github.event_name }}", "VERSION": "${{ inputs.version }}", "REF": "${{ github.ref }}", "SHA": "${{ github.sha }}"}
RELEASE_PUBLISH_ENV = {"GH_TOKEN": "${{ github.token }}", "SHA": "${{ github.sha }}"}
RELEASE_RUNNERS = {"linux-arm64": "ubuntu-24.04-arm", "windows-x86-64": "windows-2025"}
# a job that runs the parts of the suite beside one another, each on a runner of its own; a red part ends no other
PARTS_STRATEGY = {"fail-fast": False, "matrix": {"part": list(PARTS)}}
PART_ENV = {"PART": "${{ matrix.part }}"}
WINDOWS_VERDICT = 'echo "the parts of the suite ended with $SUITE"; [ "$SUITE" = success ]'
START_LINE = 'echo "REVIEW_STARTED=$(date +%s)" >> "$GITHUB_ENV"'  # the one write to GITHUB_ENV


def parse(text):
    data = kit.load_yaml(text)
    if not isinstance(data, dict) or not isinstance(data.get("jobs"), dict):
        raise ValueError("no jobs")
    on = data.get("on", data.get(True))  # YAML 1.1 reads the bare key `on` as a boolean
    return data, on if isinstance(on, dict) else {}


def unreadable(name, e):
    return [f"{name}: cannot be read as a workflow: {type(e).__name__}: {(str(e).splitlines() or [''])[0]}"]


def strings(node, path=()):
    """(the keys that lead to it, the text) of every string in parsed YAML; an item of a list is
    named by its index."""
    if isinstance(node, dict):
        for key, value in node.items():
            yield from strings(value, path + (str(key),))
    elif isinstance(node, list):
        for n, value in enumerate(node):
            yield from strings(value, path + (str(n),))
    elif isinstance(node, str):
        yield path, node


def secret_errors(name, data, allowed):
    """A secret may only be read as `${{ secrets.<NAME> }}`, alone, as the value of a variable in the
    `env:` of a job's last step, the one that decides, and only the names in `allowed`, each of which
    must be read. A step before it, an install among them, never holds the credential."""
    errors, read = [], set()
    for path, value in strings(data):
        # the whole value, not what a non-greedy match of `}}` leaves: a literal `}}` inside the expression
        # hides nothing, and the forge resolves context names case-insensitively
        if not ((path and path[-1] == "if") or "${{" in value) or not re.search(r"\bsecrets\b", value, re.I):
            continue
        plain = re.fullmatch(r"\$\{\{\s*secrets\.(\w+)\s*\}\}", value)
        steps = ((data.get("jobs") or {}).get(path[1]) or {}).get("steps") if len(path) == 6 else None
        last = isinstance(steps, list) and path[3] == str(len(steps) - 1)
        in_env = len(path) == 6 and path[0] == "jobs" and path[2] == "steps" and last and path[4] == "env"
        if plain and in_env and plain.group(1) in allowed:
            read.add(plain.group(1))
        else:
            errors.append(f"{name}: a secret is read at {'.'.join(path)}: only {sorted(allowed) or 'no secret'} may be read, "
                          f"as plain `secrets.<NAME>` in the env of the job's last step")
    if read != set(allowed):
        errors.append(f"{name}: the secrets read must be exactly {sorted(allowed)}, found {sorted(read)}")
    return errors


def common(name, text, data, secrets, runner="ubuntu-24.04", image_jobs=(), runners=None, parts=None, granted=None):
    """The facts of every workflow; `image_jobs` names the jobs that may run in a container, whose
    container the caller checks, `runners` the label of each job that runs on another than `runner`,
    `parts` the one job with a `strategy`, the parts of the suite, and `granted` the one job with permissions of
    its own, which the caller checks too."""
    errors = []
    # the parsed steps, not the text: a flow-style step or a quoted key is a step too
    for used in [str(s["uses"]) for job in data["jobs"].values() for s in (job.get("steps") or []) if "uses" in s]:
        if not re.fullmatch(r"[\w.-]+/[\w./-]+@[0-9a-f]{40}", used):
            errors.append(f"{name}: action not pinned by commit SHA: {used}")
    for line in text.splitlines():
        # every spelling of an install: pip, pip3, pip3.12, pipx, python -m pip, with options before `install`
        if re.search(r"\bpip(?:3(?:\.\d+)?|x)?\"?(?:\s+-\S+)*\s+install\b", line) and "--require-hashes" not in line:
            errors.append(f"{name}: pip install without --require-hashes")
    if "defaults" in data:
        errors.append(f"{name}: the workflow sets `defaults`: a shell nobody pinned can turn every step into a no-op")
    if "env" in data:
        errors.append(f"{name}: the workflow sets `env`: a variable the deciding step inherits from there is read by no fact")
    for jid, job in data["jobs"].items():
        steps = job.get("steps") or []
        if "uses" in job:
            errors.append(f"{name}: job {jid} calls another workflow; a waiver could not tell what it covers")
        if "strategy" in job and jid != parts:
            errors.append(f"{name}: job {jid} has a `strategy`: a matrix gives its check other names than the one that is read")
        if "permissions" in job and jid != granted:
            errors.append(f"{name}: job {jid} sets its own permissions, which replace the workflow's grant that the facts read")
        if "env" in job:
            errors.append(f"{name}: job {jid} sets `env`: a variable the deciding step inherits from there is read by no fact")
        for run in (str(s.get("run", "")) for s in steps):
            # the shell of a later step sources what an earlier one wrote there: only the pinned start line may
            if re.search(r"GITHUB_(?:ENV|PATH)", run) and run.strip() != START_LINE:
                errors.append(f"{name}: job {jid} has a step that writes GITHUB_ENV or GITHUB_PATH: only the start-time line may")
            if re.search(r"\b(?:git\s+(?:checkout|fetch|pull|switch)|gh\s+pr\s+checkout)\b", run):
                errors.append(f"{name}: job {jid} has a step that checks out or fetches by hand: that can be pull-request code")
        if "services" in job or ("container" in job and jid not in image_jobs):
            errors.append(f"{name}: job {jid} runs in a container or beside services: their images are pinned by no fact")
        label = (runners or {}).get(jid, runner)
        if job.get("runs-on") != label:
            errors.append(f"{name}: job {jid} runner image is not pinned to {label}")
        if "timeout-minutes" not in job:
            errors.append(f"{name}: job {jid} has no timeout")
        if "continue-on-error" in job or any("continue-on-error" in s for s in steps):
            errors.append(f"{name}: job {jid} uses continue-on-error")
        if any("if" in s for s in steps):
            errors.append(f"{name}: job {jid} has a step that may be skipped (`if`)")
        if "defaults" in job:
            errors.append(f"{name}: job {jid} sets `defaults`: a shell nobody pinned can turn every step into a no-op")
        if any("shell" in s or "working-directory" in s for s in steps):
            errors.append(f"{name}: job {jid} has a step with its own shell or working directory")
        if any("${{" in str(s.get("run", "")) for s in steps):
            errors.append(f"{name}: job {jid} has a run line that interpolates an expression into the shell: pass the value through env")
    return errors + secret_errors(name, data, secrets)


def deciding_step(name, steps, command, what, env_keys):
    """The last step runs `command` and nothing else decides how: only name, env and run, and the
    env carries exactly `env_keys` (a BASH_ENV or a PYTHONSTARTUP there would run before it)."""
    last = steps[-1] if steps else {}
    errors = []
    if str(last.get("run", "")).strip() != command:
        errors.append(f"{name}: the last step must be the {what} step, running exactly `{command}`")
    if set(last) - STEP_KEYS:
        errors.append(f"{name}: the {what} step may carry only name, env and run, found {sorted(set(last) - STEP_KEYS)}")
    if set(last.get("env") or {}) != env_keys:
        errors.append(f"{name}: the {what} step's env must be exactly {sorted(env_keys)}, found {sorted(last.get('env') or {})}")
    return errors, last


def checkout_errors(name, steps):
    """Exactly one checkout, and it keeps no credential in the clone the later steps run in."""
    checkouts = [s.get("with") or {} for s in steps if "actions/checkout@" in str(s.get("uses", ""))]
    errors = [] if len(checkouts) == 1 else [f"{name}: expected exactly one checkout, found {len(checkouts)}"]
    for with_ in checkouts:
        if with_.get("persist-credentials") is not False:
            errors.append(f"{name}: the checkout must set persist-credentials: false")
    return errors


def flow_errors(name, jobs, needs):
    """What decides whether a job runs: `needs` names each job of the workflow with the jobs it reads the end of. A job
    that reads others runs however they ended, or one of them skips it and the skip reports success; every other job has
    no `if` and waits for none."""
    errors = []
    if list(jobs) != list(needs):
        errors.append(f"{name}: jobs must be exactly [{', '.join(needs)}]")
    for jid, read in needs.items():
        job = jobs.get(jid) or {}
        if not read and "if" in job:
            errors.append(f"{name}: the job {jid} may be skipped (`if`), and a skipped job reports success")
        if read and job.get("if") != "always()":
            errors.append(f"{name}: the job {jid} must have the `if` always(): a job it needs that ends red would skip it, and a skipped job reports success")
        if (job.get("needs") or []) != read:
            errors.append(f"{name}: the job {jid} must need exactly {read}, found {job.get('needs')}")
    return errors


def parts_errors(name, jid, job, command):
    """A job that runs the suite in its parts: the matrix of exactly PARTS, and a last step that runs the part of its leg."""
    errors = []
    if job.get("strategy") != PARTS_STRATEGY:
        errors.append(f"{name}: the job {jid} must run exactly the parts of the suite, `strategy` {PARTS_STRATEGY}, found {job.get('strategy')}")
    step, last = deciding_step(name, job.get("steps") or [], command, "compiler", set(PART_ENV))
    if (last.get("env") or {}) != PART_ENV:
        errors.append(f"{name}: the compiler step must run the part of its leg, env {PART_ENV}")
    return errors + step


SDK_WITH = {"global-json-file": GLOBAL_JSON}


def sdk_step_errors(name, steps):
    """Exactly one SDK step, and it takes the version from compiler/global.json and nothing else: a
    version typed here, a channel or a second SDK is a toolchain nobody pinned in one place. Counted
    are actions/setup-dotnet steps: an SDK that a `run` step installs is not seen by this check."""
    sdk = [s for s in steps if str(s.get("uses", "")).startswith("actions/setup-dotnet@")]
    if len(sdk) != 1 or (sdk[0].get("with") or {}) != SDK_WITH:
        return [f"{name}: the SDK step must be one actions/setup-dotnet step whose `with` is exactly {SDK_WITH}"]
    return []


def pr_push_errors(name, on, exactly=None):
    """The events of a job that must run on every pull request event and every push to main, unfiltered. `exactly`, where
    given, is the whole list of the job's pull_request types."""
    errors = []
    if set(on) != {"pull_request", "push"}:
        errors.append(f"{name}: triggers are {sorted(map(str, on))}, expected pull_request and push")
    pr, push = on.get("pull_request") or {}, on.get("push") or {}
    got = set(pr.get("types") or [])
    if exactly is not None and got != exactly:
        errors.append(f"{name}: pull_request types must be exactly {sorted(exactly)}: the job reads neither the title nor the description")
    elif exactly is None and not PR_TYPES <= got:
        errors.append(f"{name}: pull_request types must include {sorted(PR_TYPES)}")
    if push.get("branches") != ["main"]:
        errors.append(f"{name}: push must be limited to the branch main")
    if set(pr) - {"types"} or set(push) - {"branches"}:
        errors.append(f"{name}: a path filter or branch filter can skip the gates")
    return errors


def gates_facts(text):
    name = "gates.yml"
    try:
        data, on = parse(text)
    except (yaml.YAMLError, ValueError) as e:
        return unreadable(name, e)
    needs = {**{jid: [] for jid in kit.GATES_READS}, "gates": list(kit.GATES_READS)}
    errors = common(name, text, data, set(), image_jobs=needs, parts="suite") + pr_push_errors(name, on) + flow_errors(name, data["jobs"], needs)
    if data.get("permissions") != {"contents": "read", "issues": "read", "packages": "read", "pull-requests": "read"}:
        errors.append(f"{name}: permissions must be exactly contents: read, issues: read, packages: read, pull-requests: read")
    containers = {jid: job.get("container") for jid, job in data["jobs"].items()}
    for jid, container in containers.items():
        if not (isinstance(container, dict) and set(container) == {"image", "credentials"}
                and re.fullmatch(re.escape(IMAGE) + r"@sha256:[0-9a-f]{64}", str(container.get("image")))
                and container.get("credentials") == IMAGE_CREDENTIALS):
            errors.append(f"{name}: the job {jid} must run in {IMAGE} named by its digest, @sha256: and 64 hex digits, "
                          f"pulled with the job's token as {IMAGE_CREDENTIALS}, found {container}")
        if any(str(s.get("uses", "")).startswith("actions/setup-dotnet@") for s in data["jobs"][jid].get("steps") or []):
            errors.append(f"{name}: the job {jid} takes its SDK from the image, whose {DOCKERFILE} pins the version of "
                          f"{GLOBAL_JSON}: an SDK step installs another one")
    if len({str(container) for container in containers.values()}) > 1:
        errors.append(f"{name}: the jobs run in more than one image: what one of them checked, another did not run with")
    replay, _ = deciding_step(name, (data["jobs"].get("self-tests") or {}).get("steps") or [], '"$RUNNER_TEMP/venv/bin/python" tools/red_proof.py', "replay", set())
    errors += replay + parts_errors(name, "suite", data["jobs"].get("suite") or {}, 'python3 tools/compiler_gate.py --part "$PART"')
    speed, _ = deciding_step(name, (data["jobs"].get("speed") or {}).get("steps") or [], "python3 tools/speed_gate.py", "speed", set())
    errors += speed
    job = data["jobs"].get("gates") or {}
    step, last = deciding_step(name, job.get("steps") or [], '"$RUNNER_TEMP/venv/bin/python" tools/gates.py', "gates", {"GH_TOKEN", "PR_NUMBER", "SELF_TESTS", "SUITE", "SPEED"})
    errors += step
    for variable, jid in (("SELF_TESTS", "self-tests"), ("SUITE", "suite"), ("SPEED", "speed")):
        if (last.get("env") or {}).get(variable) != f"${{{{ needs.{jid}.result }}}}":
            errors.append(f"{name}: the gates step needs {variable} from what the job {jid} ended with")
    if (last.get("env") or {}).get("PR_NUMBER") != "${{ github.event.pull_request.number }}":
        errors.append(f"{name}: the gates step needs PR_NUMBER from the pull request event")
    return errors


def read_pin(text):
    """The LLVM major the compiler pins, from the text of CLANG_CS, or None where it names none."""
    match = PIN.search(text)
    return int(match.group(1)) if match else None


def llvm_errors(name, steps, pin, script=LLVM_RUN, platform="x86_64-pc-windows-msvc"):
    """A compiler job's install of the pinned LLVM: one step that runs exactly `script`, LLVM_RUN on
    Windows, with nothing in its env but the release, of the major the compiler pins, and its SHA-256;
    before it one cache of the archive, keyed by that release and the archive's `platform`."""
    installs = [i for i, s in enumerate(steps) if str(s.get("run", "")).strip() == script]
    if len(installs) != 1:
        return [f"{name}: expected exactly one step that installs the pinned LLVM, running exactly the pinned script, found {len(installs)}"]
    i = installs[0]
    step = steps[i]
    env = step.get("env") or {}
    errors = []
    if set(step) - STEP_KEYS:
        errors.append(f"{name}: the LLVM install may carry only name, env and run, found {sorted(set(step) - STEP_KEYS)}")
    if set(env) != LLVM_ENV:
        errors.append(f"{name}: the LLVM install's env must be exactly {sorted(LLVM_ENV)}, found {sorted(env)}")
    version = str(env.get("LLVM_VERSION", ""))
    match = re.fullmatch(r"(\d+)\.\d+\.\d+", version)
    if pin is None or not match or int(match.group(1)) != pin:
        errors.append(f"{name}: LLVM_VERSION is {version}, while {CLANG_CS} pins LLVM {pin}")
    if not re.fullmatch(r"[0-9a-f]{64}", str(env.get("LLVM_SHA256", ""))):
        errors.append(f"{name}: LLVM_SHA256 must be the archive's SHA-256, 64 hex digits")
    caches = [j for j, s in enumerate(steps) if str(s.get("uses", "")).startswith("actions/cache@")]
    expected = {"path": LLVM_ARCHIVE, "key": f"llvm-{version}-{platform}"}
    if len(caches) != 1 or caches[0] > i or (steps[caches[0]].get("with") or {}) != expected:
        errors.append(f"{name}: expected one cache of the archive before the install, with exactly {expected}")
    return errors


def compiler_facts(text, pin):
    name = "compiler-windows.yml"
    try:
        data, on = parse(text)
    except (yaml.YAMLError, ValueError) as e:
        return unreadable(name, e)
    needs = {"windows": [], "compiler-windows": ["windows"]}
    errors = common(name, text, data, set(), runner="windows-2025", runners={"compiler-windows": "ubuntu-24.04"}, parts="windows") + pr_push_errors(name, on, COMPILER_PR_TYPES)
    errors += flow_errors(name, data["jobs"], needs)
    if data.get("permissions") != {"contents": "read"}:
        errors.append(f"{name}: permissions must be exactly contents: read")
    job = data["jobs"].get("windows") or {}
    steps = job.get("steps") or []
    errors += checkout_errors(name, steps)
    errors += sdk_step_errors(name, steps)
    errors += llvm_errors(name, steps, pin)
    errors += parts_errors(name, "windows", job, "python tools/compiler_gate.py --part $env:PART")
    verdict = (data["jobs"].get("compiler-windows") or {}).get("steps") or []
    step, last = deciding_step(name, verdict, WINDOWS_VERDICT, "verdict", {"SUITE"})
    if (last.get("env") or {}).get("SUITE") != "${{ needs.windows.result }}":
        errors.append(f"{name}: the verdict step needs SUITE from what the job windows ended with")
    return errors + step


def arm_facts(text, pin):
    """compiler-windows.yml's facts for the job on the forge's Arm runner, with its own LLVM script and its gate's Arm call."""
    name = "compiler-arm.yml"
    try:
        data, on = parse(text)
    except (yaml.YAMLError, ValueError) as e:
        return unreadable(name, e)
    errors = common(name, text, data, set(), runner=ARM_RUNNER) + pr_push_errors(name, on, COMPILER_PR_TYPES)
    if data.get("permissions") != dict(contents="read"):
        errors.append(f"{name}: permissions must be exactly contents: read")
    if list(data["jobs"]) != ["compiler-arm"]:
        errors.append(f"{name}: jobs must be exactly [compiler-arm]")
    job = data["jobs"].get("compiler-arm") or {}
    if "if" in job:
        errors.append(f"{name}: the job compiler-arm may be skipped (`if`), and a skipped job reports success")
    steps = job.get("steps") or []
    errors += checkout_errors(name, steps) + sdk_step_errors(name, steps) + llvm_errors(name, steps, pin, LLVM_ARM_RUN, "aarch64-linux")
    step, _ = deciding_step(name, steps, "python3 tools/compiler_gate.py --arm", "compiler", set())
    return errors + step


def image_facts(text):
    name = "image.yml"
    try:
        data, on = parse(text)
    except (yaml.YAMLError, ValueError) as e:
        return unreadable(name, e)
    errors = common(name, text, data, set())
    if set(on) != {"push", "workflow_dispatch"} or on.get("push") != {"paths": IMAGE_PATHS} or on.get("workflow_dispatch"):
        errors.append(f"{name}: triggers must be exactly a push that changes {IMAGE_PATHS}, on any branch, and a manual dispatch")
    if data.get("permissions") != {"contents": "read", "packages": "write"}:
        errors.append(f"{name}: permissions must be exactly contents: read, packages: write")
    if list(data["jobs"]) != ["image"]:
        errors.append(f"{name}: jobs must be exactly [image]")
    job = data["jobs"].get("image") or {}
    if "if" in job:
        errors.append(f"{name}: the job image may be skipped (`if`)")
    steps = job.get("steps") or []
    errors += checkout_errors(name, steps)
    step, last = deciding_step(name, steps, IMAGE_RUN, "publish", set(IMAGE_ENV))
    errors += step
    if (last.get("env") or {}) != IMAGE_ENV:
        errors.append(f"{name}: the publish step's env must be exactly {IMAGE_ENV}")
    return errors


def release_facts(text, pin, gates):
    """release.yml's facts; `gates` is the text of gates.yml, whose image the Linux build runs in."""
    name = "release.yml"
    try:
        data, on = parse(text)
        image = parse(gates)[0]["jobs"]["gates"]["container"]
    except (yaml.YAMLError, ValueError, KeyError, TypeError) as e:
        return unreadable(name, e)
    jobs = data["jobs"]
    errors = common(name, text, data, set(), image_jobs=["linux-x86-64"], runners=RELEASE_RUNNERS, granted="publish")
    if set(on) != {"pull_request", "workflow_dispatch"} or on.get("pull_request") != {"paths": RELEASE_PATHS}:
        errors.append(f"{name}: triggers must be exactly a manual dispatch and a pull request that changes {RELEASE_PATHS}")
    version = ((on.get("workflow_dispatch") or {}).get("inputs") or {}).get("version") or {}
    if version.get("required") is not True or version.get("type") != "string" or "default" in version:
        errors.append(f"{name}: a dispatch must name the version: a required string without a default")
    if data.get("permissions") != {"contents": "read", "checks": "read", "packages": "read"}:
        errors.append(f"{name}: permissions must be exactly contents: read, checks: read, packages: read")
    if list(jobs) != ["ready", *SYSTEMS, "publish"]:
        errors.append(f"{name}: jobs must be exactly {['ready', *SYSTEMS, 'publish']}")
    for jid, job in jobs.items():
        needs = [] if jid == "ready" else ["ready", *SYSTEMS] if jid == "publish" else ["ready"]
        if (job.get("needs") or []) != needs:
            errors.append(f"{name}: the job {jid} must need exactly {needs}, found {job.get('needs')}")
        if job.get("if") != (RELEASE_IF if jid == "publish" else None):
            errors.append(f"{name}: the job {jid} has the `if` {job.get('if')!r}: `publish` alone has one, exactly {RELEASE_IF!r}")
        errors += checkout_errors(f"{name}: {jid}", job.get("steps") or [])
    if (jobs.get("linux-x86-64") or {}).get("container") != image:
        errors.append(f"{name}: the job linux-x86-64 must run in the image of gates.yml, {image}")
    for system in SYSTEMS:
        steps = (jobs.get(system) or {}).get("steps") or []
        if system in RELEASE_RUNNERS:
            script, platform = (LLVM_RUN, "x86_64-pc-windows-msvc") if system.startswith("windows") else (LLVM_ARM_RUN, "aarch64-linux")
            errors += sdk_step_errors(f"{name}: {system}", steps) + llvm_errors(f"{name}: {system}", steps, pin, script, platform)
        python = "python" if system.startswith("windows") else "python3"
        errors += deciding_step(f"{name}: {system}", steps[:-1], f"{python} tools/release.py --build {system}", "build", set())[0]
        handed = {"name": system, "path": "release/", "if-no-files-found": "error", "retention-days": 7}
        if not steps or not str(steps[-1].get("uses", "")).startswith("actions/upload-artifact@") or steps[-1].get("with") != handed:
            errors.append(f"{name}: the last step of {system} must hand over what was packed: actions/upload-artifact with exactly {handed}")
    job = jobs.get("publish") or {}
    if job.get("permissions") != RELEASE_GRANT:
        errors.append(f"{name}: the job publish must have exactly the permissions {RELEASE_GRANT}")
    steps = job.get("steps") or []
    used = [(str(s.get("uses", "")).split("@")[0], s.get("with")) for s in steps[1:-1]]
    if used != [("actions/download-artifact", {"path": "release", "merge-multiple": True}), ("actions/attest-build-provenance", {"subject-path": "release/*"})]:
        errors.append(f"{name}: before it publishes, the job publish must take the files of this run into release/ and attest each of them, found {used}")
    for jid, env, command, what in (("ready", RELEASE_READY_ENV, "--ready", "ready"), ("publish", RELEASE_PUBLISH_ENV, "--publish", "publish")):
        step, last = deciding_step(name, (jobs.get(jid) or {}).get("steps") or [], f"python3 tools/release.py {command}", what, set(env))
        errors += step
        if (last.get("env") or {}) != env:
            errors.append(f"{name}: the {what} step's env must be exactly {env}")
    return errors


def dockerfile_facts(text, global_json, pin):
    """The image's facts, against the SDK version `global_json` pins and the LLVM major the compiler pins."""
    name = DOCKERFILE
    args = dict(re.findall(r"(?m)^ARG (\w+)=(\S+)$", text))
    errors = []
    froms = re.findall(r"(?m)^FROM\s+(\S+)", text)
    if len(froms) != 1 or not re.fullmatch(r"[\w./-]+(?::[\w.-]+)?@sha256:[0-9a-f]{64}", froms[0]):
        errors.append(f"{name}: one FROM, its image named by its digest, found {froms}")
    try:
        sdk = json.loads(global_json)["sdk"]["version"]
    except (ValueError, KeyError, TypeError) as e:
        sdk = None
        errors.append(f"{name}: {GLOBAL_JSON} names no SDK version: {type(e).__name__}")
    if args.get("DOTNET_SDK") != sdk:
        errors.append(f"{name}: ARG DOTNET_SDK is {args.get('DOTNET_SDK')}, while {GLOBAL_JSON} pins {sdk}")
    for arg, digits, check in (("DOTNET_SHA512", 128, 'echo "$DOTNET_SHA512  /tmp/sdk.tar.gz" | sha512sum -c -'),
                               ("GH_SHA256", 64, 'echo "$GH_SHA256  /tmp/gh.tar.gz" | sha256sum -c -'),
                               ("LLVM_KEY", 40, 'grep -qx "fpr:::::::::$LLVM_KEY:"')):
        if not re.fullmatch(r"[0-9a-fA-F]{%d}" % digits, args.get(arg, "")) or check not in text:
            errors.append(f"{name}: a download is used unchecked: ARG {arg} of {digits} hex digits and `{check}` must both stand")
    if not re.fullmatch(r"\d+", args.get("LLVM_MAJOR", "")):
        errors.append(f"{name}: ARG LLVM_MAJOR must be a major release")
    installed = " ".join(re.findall(r"apt-get install -y --no-install-recommends ([^&]*)", text)).split()
    for package in LLVM_PACKAGES:
        if package not in installed:
            errors.append(f"{name}: the image must install {package}, a package LLVM publishes")
    if pin is None or args.get("LLVM_MAJOR") != str(pin):
        errors.append(f"{name}: ARG LLVM_MAJOR is {args.get('LLVM_MAJOR')}, while {CLANG_CS} pins LLVM {pin}")
    return errors


def review_facts(text):
    name = "review.yml"
    try:
        data, on = parse(text)
    except (yaml.YAMLError, ValueError) as e:
        return unreadable(name, e)
    errors = common(name, text, data, REVIEW_SECRETS)
    if set(on) != {"pull_request_target", "workflow_dispatch"}:
        errors.append(f"{name}: trigger must be pull_request_target plus workflow_dispatch, found {sorted(map(str, on))}")
    if (on.get("pull_request_target") or {}).get("types") != REVIEW_TYPES:
        errors.append(f"{name}: pull_request_target types must be exactly {REVIEW_TYPES}")
    pr_input = (((on.get("workflow_dispatch") or {}).get("inputs") or {}).get("pr") or {})
    if pr_input.get("required") is not True:
        errors.append(f"{name}: the dispatch input pr must be required")
    if data.get("permissions") != {"contents": "read", "issues": "write", "pull-requests": "write", "statuses": "write"}:
        errors.append(f"{name}: permissions must be exactly contents: read, issues: write, pull-requests: write, statuses: write")
    if list(data["jobs"]) != ["review-run"]:
        errors.append(f"{name}: jobs must be exactly [review-run]")
    job = data["jobs"].get("review-run") or {}
    if "concurrency" in data:
        errors.append(f"{name}: concurrency belongs on the job: at workflow level a run whose job is skipped cancels a running review")
    if job.get("concurrency") != {"group": REVIEW_GROUP, "cancel-in-progress": True}:
        errors.append(f"{name}: the job's concurrency must be one review per pull request, dispatched or not, cancelling the older run")
    if " ".join(str(job.get("if", "")).split()) != REVIEW_IF:
        errors.append(f"{name}: the job `if` is not the pinned rule (default branch only, no Draft, no outsider, no Ready of a head labelled reviewed-<sha>)")
    steps = job.get("steps") or []
    checkouts = [s.get("with") or {} for s in steps if "actions/checkout@" in str(s.get("uses", ""))]
    for with_ in checkouts:
        if with_.get("ref") != REVIEW_REF or "repository" in with_:
            errors.append(f"{name}: the checkout must name the default branch and no other repository: anything else can be pull-request code")
        if with_.get("persist-credentials") is not False:
            errors.append(f"{name}: the checkout must set persist-credentials: false")
    if len(checkouts) != 1:
        errors.append(f"{name}: expected exactly one checkout, found {len(checkouts)}")
    step, last = deciding_step(name, steps, '"$RUNNER_TEMP/venv/bin/python" tools/review/review.py', "review",
                               {"GH_TOKEN", "PR_NUMBER", "REVIEW_TIMEOUT_MIN", "CLAUDE_CODE_OAUTH_TOKEN"})
    errors += step
    if (last.get("env") or {}).get("PR_NUMBER") != REVIEW_PR:
        errors.append(f"{name}: the review step needs PR_NUMBER from the pull request event or the dispatch input")
    # the budget the script is told is the review step's own, and the job's timeout is that number
    if (last.get("env") or {}).get("REVIEW_TIMEOUT_MIN") != job.get("timeout-minutes") or job.get("timeout-minutes") is None:
        errors.append(f"{name}: REVIEW_TIMEOUT_MIN on the review step must equal the job's timeout-minutes")
    if not steps or str(steps[0].get("run", "")).strip() != START_LINE:
        errors.append(f"{name}: the first step must note the start time, exactly `{START_LINE}`: the deadline counts from it")
    installs = re.findall(r"@anthropic-ai/claude-code(\S*)", text)
    if not installs or not all(re.fullmatch(r"@\d+\.\d+\.\d+;?", v) for v in installs):
        errors.append(f"{name}: the Claude CLI must be installed at an exact version")
    if not any(re.search(r"^\s*claude --version\s*$", str(s.get("run", "")), re.M) for s in steps):
        errors.append(f"{name}: the Claude CLI install must be proven by running the binary, on a line of its own")
    return errors


def lint(root):
    """(errors, how many workflow files were read)."""
    errors, read = [], 0
    try:
        listed = sorted(os.listdir(os.path.join(root, WORKFLOWS)))
    except OSError as e:
        return [f"{WORKFLOWS} cannot be listed: {type(e).__name__}"], 0
    try:
        pin = read_pin(kit.read(os.path.join(root, CLANG_CS)))
    except OSError as e:
        pin = None
        errors.append(f"{CLANG_CS}: cannot be read: {type(e).__name__}")
    if pin is None:
        errors.append(f"{CLANG_CS} names no PinnedMajor: the LLVM of the image and of the Windows job is held to nothing")
    def release(text):
        return release_facts(text, pin, kit.read(os.path.join(root, WORKFLOWS, "gates.yml")))

    for fname, facts in (("compiler-arm.yml", lambda text: arm_facts(text, pin)), ("compiler-windows.yml", lambda text: compiler_facts(text, pin)), ("gates.yml", gates_facts),
                         ("image.yml", image_facts), ("release.yml", release), ("review.yml", review_facts)):
        try:
            text = kit.read(os.path.join(root, WORKFLOWS, fname))
        except OSError as e:
            errors.append(f"{fname}: cannot be read: {type(e).__name__}")
            continue
        read += 1
        errors += facts(text)
    if listed != FILES:
        errors.append(f"workflows are {listed}: a workflow without facts here is unchecked configuration")
    try:
        errors += dockerfile_facts(kit.read(os.path.join(root, DOCKERFILE)), kit.read(os.path.join(root, GLOBAL_JSON)), pin)
    except OSError as e:
        errors.append(f"{DOCKERFILE}: cannot be read with {GLOBAL_JSON}: {type(e).__name__}")
    return errors, read


PLAIN_JOB = "  extra:\n    runs-on: ubuntu-24.04\n    timeout-minutes: 5\n    steps:\n      - run: echo ok\n"
SDK = ("      - uses: actions/setup-dotnet@a98b56852c35b8e3190ac28c8c2271da59106c68  # v6.0.0\n"
       "        with:\n"
       "          global-json-file: compiler/global.json\n")
LLVM_CACHE_STEP = ("      - uses: actions/cache@55cc8345863c7cc4c66a329aec7e433d2d1c52a9  # v6.1.0\n"
                   "        with:\n"
                   "          path: ${{ runner.temp }}/llvm-archive\n"
                   "          key: llvm-23.1.4-x86_64-pc-windows-msvc\n")
START = '        run: echo "REVIEW_STARTED=$(date +%s)" >> "$GITHUB_ENV"\n'
SECRET = "          CLAUDE_CODE_OAUTH_TOKEN: ${{ secrets.CLAUDE_CODE_OAUTH_TOKEN }}\n"
COMPILER_STEP = "      - name: Build and test a part of the compiler's suite\n"
LEG_ENV = "          PART: ${{ matrix.part }}\n"
# (file, or file#job for the lines of that job alone, case, anchor that occurs exactly once there, replacement, text the error must contain)
MUTATIONS = [
    ("gates.yml", "edits no longer re-run the gates", "ready_for_review, edited]", "ready_for_review]", "pull_request types"),
    ("gates.yml", "a path filter", "    branches: [main]\n", "    branches: [main]\n    paths: ['tools/**']\n", "path filter"),
    ("gates.yml", "another trigger", "    branches: [main]\n", "    branches: [main]\n  workflow_dispatch:\n", "triggers are"),
    ("gates.yml", "pushes to another branch count as main", "    branches: [main]\n", "    branches: [main, next]\n", "push must be limited"),
    ("gates.yml#gates", "the gates job can be skipped", "    if: always()\n", "    if: github.actor != 'x'\n",
     "must have the `if` always()"),
    ("gates.yml#gates", "a floating runner image", "runs-on: ubuntu-24.04", "runs-on: ubuntu-latest", "runner image"),
    ("gates.yml#gates", "an action by tag", "actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1", "actions/checkout@v7", "not pinned"),
    ("gates.yml#gates", "a flow-style step whose action is not pinned", "      - name: Install pinned dependencies\n",
     "      - {uses: actions/setup-node@v4}\n      - name: Install pinned dependencies\n", "not pinned"),
    ("gates.yml#gates", "pip without hashes", "--quiet --require-hashes -r", "--quiet -r", "--require-hashes"),
    ("gates.yml#gates", "pip3 without hashes", '          python3 -m venv "$RUNNER_TEMP/venv"\n',
     '          python3 -m venv "$RUNNER_TEMP/venv"\n          pip3 install pyyaml\n', "--require-hashes"),
    ("gates.yml#gates", "pip with an option before install, without hashes", '          python3 -m venv "$RUNNER_TEMP/venv"\n',
     '          python3 -m venv "$RUNNER_TEMP/venv"\n          pip -q install pyyaml\n', "--require-hashes"),
    ("gates.yml#gates", "pipx without hashes", '          python3 -m venv "$RUNNER_TEMP/venv"\n',
     '          python3 -m venv "$RUNNER_TEMP/venv"\n          pipx install pyyaml\n', "--require-hashes"),
    ("gates.yml#gates", "a job-level permissions grant", "    timeout-minutes: 20\n", "    timeout-minutes: 20\n    permissions: write-all\n",
     "sets its own permissions"),
    ("gates.yml#gates", "a job-level env", "    timeout-minutes: 20\n", "    timeout-minutes: 20\n    env:\n      BASH_ENV: x\n", "sets `env`"),
    ("gates.yml", "a workflow-level env", "\njobs:\n", "\nenv:\n  BASH_ENV: x\n\njobs:\n", "the workflow sets `env`"),
    ("gates.yml", "a shell file sourced before the gates step", "          GH_TOKEN: ${{ github.token }}\n",
     "          GH_TOKEN: ${{ github.token }}\n          BASH_ENV: x\n", "env must be exactly"),
    ("gates.yml#gates", "a step that writes GITHUB_ENV", '          python3 -m venv "$RUNNER_TEMP/venv"\n',
     '          python3 -m venv "$RUNNER_TEMP/venv"\n          echo "BASH_ENV=x" >> "$GITHUB_ENV"\n', "writes GITHUB_ENV"),
    ("gates.yml", "a secret read as Secrets", "          GH_TOKEN: ${{ github.token }}\n",
     "          GH_TOKEN: ${{ github.token }}\n          KEY: ${{ Secrets.DEPLOY_KEY }}\n", "a secret is read"),
    ("gates.yml", "a secret behind a literal }}", "          GH_TOKEN: ${{ github.token }}\n",
     "          GH_TOKEN: ${{ github.token }}\n          KEY: \"${{ format('}}', secrets.DEPLOY_KEY) }}\"\n", "a secret is read"),
    ("gates.yml", "the local flag in CI", "tools/gates.py'", "tools/gates.py --local'", "must be the gates step"),
    ("gates.yml", "a swallowed failure", "tools/gates.py'", "tools/gates.py || true'", "must be the gates step"),
    ("gates.yml", "a shell that runs nothing", "      - name: Run every gate\n", "      - name: Run every gate\n        shell: true {0}\n",
     "own shell or working directory"),
    ("gates.yml", "the gates step runs somewhere else", "      - name: Run every gate\n",
     "      - name: Run every gate\n        working-directory: /tmp\n", "may carry only name, env and run"),
    ("gates.yml", "a default shell for every step", "\njobs:\n", "\ndefaults:\n  run:\n    shell: true {0}\n\njobs:\n", "the workflow sets `defaults`"),
    ("gates.yml#gates", "a default shell for the job", "    runs-on:", "    defaults:\n      run:\n        shell: true {0}\n    runs-on:",
     "job gates sets `defaults`"),
    ("gates.yml#gates", "no timeout", "    timeout-minutes: 20\n", "", "no timeout"),
    ("gates.yml", "a write token", "pull-requests: read", "pull-requests: write", "permissions"),
    ("gates.yml", "no permission to read the collection ticket", "  issues: read  # pr-findings lists the collection ticket at the review cap\n",
     "", "permissions"),
    ("gates.yml", "a write token on issues", "  issues: read", "  issues: write", "permissions"),
    ("gates.yml", "continue-on-error", "      - name: Run every gate\n", "      - name: Run every gate\n        continue-on-error: true\n",
     "uses continue-on-error"),
    ("gates.yml#gates", "a job that may fail quietly", "    timeout-minutes: 20\n", "    timeout-minutes: 20\n    continue-on-error: true\n",
     "uses continue-on-error"),
    ("gates.yml", "a step that can be skipped", "      - name: Run every gate\n", "      - name: Run every gate\n        if: always()\n",
     "step that may be skipped"),
    ("gates.yml", "no pull request number", "          PR_NUMBER: ${{ github.event.pull_request.number }}\n", "", "needs PR_NUMBER"),
    ("gates.yml", "a second job that calls a workflow", "\njobs:\n", "\njobs:\n  extra:\n    uses: ./.github/workflows/x.yml\n", "calls another workflow"),
    ("gates.yml", "a second job of its own", "\njobs:\n", "\njobs:\n" + PLAIN_JOB, "jobs must be exactly [self-tests, suite, speed, gates]"),
    ("gates.yml#gates", "a red job skips the gates job", "    if: always()\n", "", "must have the `if` always()"),
    ("gates.yml#gates", "a matrix on the gates job", "    if: always()\n", "    if: always()\n    strategy:\n      matrix:\n        n: [1, 2]\n", "job gates has a `strategy`"),
    ("gates.yml#gates", "the gates job waits for the replay alone", "needs: [self-tests, suite, speed]", "needs: [self-tests]", "must need exactly"),
    ("gates.yml#gates", "the gates job does not wait for the speed", "needs: [self-tests, suite, speed]", "needs: [self-tests, suite]", "must need exactly"),
    ("gates.yml#gates", "the end of the suite typed by hand", "SUITE: ${{ needs.suite.result }}", "SUITE: success", "needs SUITE from"),
    ("gates.yml#gates", "the end of the speed typed by hand", "SPEED: ${{ needs.speed.result }}", "SPEED: success", "needs SPEED from"),
    ("gates.yml#gates", "the end of the replay read from another job", "SELF_TESTS: ${{ needs.self-tests.result }}", "SELF_TESTS: ${{ needs.suite.result }}",
     "needs SELF_TESTS from"),
    ("gates.yml#self-tests", "the replay can be skipped", "    runs-on:", "    if: github.actor != 'x'\n    runs-on:", "may be skipped"),
    ("gates.yml#self-tests", "another call than the replay", "tools/red_proof.py'", "tools/red_proof.py --self-test'", "must be the replay step"),
    ("gates.yml#suite", "a part less", "part: [fenced, stages, beside, rest]", "part: [fenced, stages, beside]", "exactly the parts of the suite"),
    ("gates.yml#suite", "a red part ends the others", "fail-fast: false", "fail-fast: true", "exactly the parts of the suite"),
    ("gates.yml#suite", "every leg runs one part", "PART: ${{ matrix.part }}", "PART: rest", "the part of its leg"),
    ("gates.yml#suite", "a swallowed failure of a part", '--part "$PART"', '--part "$PART" || true', "must be the compiler step"),
    ("gates.yml#speed", "the measurement without a verdict in place of the speed gate", "python3 tools/speed_gate.py", "python3 tools/speed_gate.py --equal", "must be the speed step"),
    ("gates.yml#suite", "a job in another image than the others", "kurz-ci@sha256:ed", "kurz-ci@sha256:ec", "more than one image"),
    ("gates.yml#gates", "the branch name in a shell line", '          python3 -m venv "$RUNNER_TEMP/venv"\n',
     '          python3 -m venv "${{ github.head_ref }}"\n', "interpolates"),
    ("gates.yml", "a secret in the gates job", "          GH_TOKEN: ${{ github.token }}\n",
     "          GH_TOKEN: ${{ github.token }}\n          KEY: ${{ secrets.DEPLOY_KEY }}\n", "a secret is read"),
    ("review.yml", "the reviewer runs the pull request's own copy", "  pull_request_target:", "  pull_request:", "trigger must be"),
    ("review.yml", "no review when a Draft goes Ready", "reopened, ready_for_review]", "reopened]", "types must be exactly"),
    ("review.yml", "Drafts are reviewed on every push", "      github.event.pull_request.draft == false &&\n", "", "pinned rule"),
    ("review.yml", "a pull request reviewed off the pipeline is reviewed again on Ready",
     "      !(github.event.action == 'ready_for_review' && contains(github.event.pull_request.labels.*.name, format('reviewed-{0}', github.event.pull_request.head.sha))) &&\n",
     "", "pinned rule"),
    ("review.yml", "a label not tied to the head skips Ready for every head",
     "      !(github.event.action == 'ready_for_review' && contains(github.event.pull_request.labels.*.name, format('reviewed-{0}', github.event.pull_request.head.sha))) &&\n",
     "      !(github.event.action == 'ready_for_review' && contains(github.event.pull_request.labels.*.name, 'reviewed-off-pipeline')) &&\n", "pinned rule"),
    ("review.yml", "anyone's pull request costs money", '\'["OWNER","MEMBER","COLLABORATOR"]\'',
     '\'["OWNER","MEMBER","COLLABORATOR","NONE"]\'', "pinned rule"),
    ("review.yml", "a dispatch on any branch runs that branch's reviewer",
     "      (github.event_name == 'workflow_dispatch' &&\n      github.ref == format('refs/heads/{0}', github.event.repository.default_branch)) ||\n",
     "      github.event_name == 'workflow_dispatch' ||\n", "pinned rule"),
    ("review.yml", "a pull request into another branch is reviewed, and its status stays on the head",
     "      github.event.pull_request.base.ref == github.event.repository.default_branch &&\n", "", "pinned rule"),
    ("review.yml", "pull-request code is checked out", "          ref: ${{ github.event.repository.default_branch }}\n",
     "          ref: ${{ github.event.pull_request.head.sha }}\n", "must name the default branch"),
    ("review.yml", "the checkout takes whatever the event points at", "          ref: ${{ github.event.repository.default_branch }}\n", "",
     "must name the default branch"),
    ("review.yml", "another repository is checked out", "          fetch-depth: 0\n", "          fetch-depth: 0\n          repository: someone/else\n",
     "must name the default branch"),
    ("review.yml", "the token stays in the checkout", "persist-credentials: false", "persist-credentials: true", "persist-credentials"),
    ("review.yml", "the budget and the timeout differ", "    timeout-minutes: 90\n", "    timeout-minutes: 60\n", "REVIEW_TIMEOUT_MIN"),
    ("review.yml", "the budget on another step than the review step", "          REVIEW_TIMEOUT_MIN: 90\n", "", "REVIEW_TIMEOUT_MIN on the review step"),
    ("review.yml", "no start time to count the deadline from", START, "        run: echo started\n", "must note the start time"),
    ("review.yml", "a checkout by hand", START, START + '      - run: git fetch origin "$HEAD" && git checkout FETCH_HEAD\n',
     "checks out or fetches by hand"),
    ("review.yml", "a pull request checked out through gh", START, START + '      - run: gh pr checkout "$PR_NUMBER"\n',
     "checks out or fetches by hand"),
    ("review.yml", "a floating Claude CLI", "claude-code@2.1.356", "claude-code@latest", "exact version"),
    ("review.yml", "an install nobody ran", "          claude --version\n", "", "proven by running"),
    ("review.yml", "a wider token", "  statuses: write\n", "  statuses: write\n  actions: write\n", "permissions must be exactly"),
    ("review.yml", "no status permission", "  statuses: write\n", "", "permissions"),
    ("review.yml", "no permission to post on the issue that collects lows", "  issues: write  # low findings are collected on an issue\n", "",
     "permissions"),
    ("review.yml", "pull-request text in a shell line", START,
     '        run: echo "${{ github.event.pull_request.title }}" >> "$GITHUB_ENV"\n', "interpolates"),
    ("review.yml", "the dispatch input in a shell line", START, '        run: echo "${{ inputs.pr }}" >> "$GITHUB_ENV"\n', "interpolates"),
    ("review.yml", "the whole event in a shell line", START, '        run: echo "${{ toJSON(github.event) }}" >> "$GITHUB_ENV"\n', "interpolates"),
    ("review.yml", "an env value in a shell line", START, '        run: echo "${{ env.TITLE }}" >> "$GITHUB_ENV"\n', "interpolates"),
    ("review.yml", "a push lets the review of a superseded head run to its end", "cancel-in-progress: true", "cancel-in-progress: false",
     "job's concurrency"),
    ("review.yml", "dispatched reviews share one group", "      group: review-${{ github.event.pull_request.number || inputs.pr }}\n",
     "      group: review-${{ github.event.pull_request.number }}\n", "job's concurrency"),
    ("review.yml", "a skipped run cancels a running review", "\njobs:\n",
     "\nconcurrency:\n  group: review-${{ github.event.pull_request.number || inputs.pr }}\n  cancel-in-progress: true\n\njobs:\n",
     "belongs on the job"),
    ("review.yml", "another secret", SECRET, SECRET + "          OTHER: ${{ secrets.DEPLOY_KEY }}\n", "a secret is read"),
    ("review.yml", "every secret at once", SECRET, SECRET + "          EVERY: ${{ toJSON(secrets) }}\n", "a secret is read"),
    ("review.yml", "a secret by index", SECRET, SECRET + "          OTHER: ${{ secrets['CLAUDE_CODE_OAUTH_TOKEN'] }}\n", "a secret is read"),
    ("review.yml", "a secret handed to an action", "          fetch-depth: 0\n",
     "          fetch-depth: 0\n          token: ${{ secrets.CLAUDE_CODE_OAUTH_TOKEN }}\n", "a secret is read"),
    ("review.yml", "the credential in a shell line", START, '        run: echo "${{ secrets.CLAUDE_CODE_OAUTH_TOKEN }}"\n', "a secret is read"),
    ("review.yml", "no credential at all", SECRET, "", "secrets read must be exactly"),
    ("review.yml", "the credential on the step that installs the CLI", "      - name: Install the Claude CLI, proven by running it\n",
     "      - name: Install the Claude CLI, proven by running it\n        env:\n"
     "          CLAUDE_CODE_OAUTH_TOKEN: ${{ secrets.CLAUDE_CODE_OAUTH_TOKEN }}\n", "a secret is read"),
    ("review.yml", "a job in a container", "    timeout-minutes: 90\n", "    timeout-minutes: 90\n    container: python:3\n",
     "container or beside services"),
    ("gates.yml#gates", "no image", "    container:\n      image:", "    labels:\n      image:", "must run in"),
    ("gates.yml#gates", "the image by tag", "kurz-ci@sha256:", "kurz-ci:latest@sha256:", "must run in"),
    ("gates.yml#gates", "another registry's image", "image: ghcr.io/symohtl/kurz-ci@", "image: docker.io/symohtl/kurz-ci@", "must run in"),
    ("gates.yml#gates", "the image pulled with another credential", "        password: ${{ github.token }}\n",
     "        password: ${{ github.actor }}\n", "must run in"),
    ("gates.yml", "a write token on the packages", "  packages: read  # the image the jobs run in\n", "  packages: write\n",
     "permissions must be exactly"),
    ("gates.yml#gates", "an SDK step of its own", "      - name: Install pinned dependencies\n",
     SDK + "      - name: Install pinned dependencies\n", "takes its SDK from the image"),
    ("image.yml", "another trigger", "  workflow_dispatch:\n", "  workflow_dispatch:\n  pull_request:\n", "triggers must be exactly"),
    ("image.yml", "the paths leave out the Dockerfile", "      - ci/Dockerfile\n", "", "triggers must be exactly"),
    ("image.yml", "pushes to main alone", "  push:\n    paths:", "  push:\n    branches: [main]\n    paths:", "triggers must be exactly"),
    ("image.yml", "a write token on the code", "  contents: read\n", "  contents: write\n", "permissions must be exactly"),
    ("image.yml", "the job can be skipped", "  image:\n    runs-on:", "  image:\n    if: github.actor != 'x'\n    runs-on:",
     "may be skipped"),
    ("image.yml", "a second job of its own", "\njobs:\n", "\njobs:\n" + PLAIN_JOB, "jobs must be exactly [image]"),
    ("image.yml", "a floating runner image", "runs-on: ubuntu-24.04", "runs-on: ubuntu-latest", "runner image"),
    ("image.yml", "the token stays in the checkout", "persist-credentials: false", "persist-credentials: true", "persist-credentials"),
    ("image.yml", "another tag published", 'docker push "ghcr.io/symohtl/kurz-ci:$SHA"', 'docker push "ghcr.io/symohtl/kurz-ci:latest"',
     "must be the publish step"),
    ("image.yml", "the token on the command line", "printf '%s' \"$GH_TOKEN\" | docker login ghcr.io -u \"$ACTOR\" --password-stdin",
     "docker login ghcr.io -u \"$ACTOR\" -p \"$GH_TOKEN\"", "must be the publish step"),
    ("image.yml", "a secret for the registry", "          GH_TOKEN: ${{ github.token }}\n", "          GH_TOKEN: ${{ secrets.GHCR_PAT }}\n",
     "a secret is read"),
    ("ci/Dockerfile", "the base by tag", "FROM ubuntu:24.04@sha256:", "FROM ubuntu:24.04\nLABEL base=sha256:", "named by its digest"),
    ("ci/Dockerfile", "a second FROM", "\nFROM ubuntu", "\nFROM ubuntu@sha256:" + "0" * 64 + " AS first\nFROM ubuntu", "named by its digest"),
    ("ci/Dockerfile", "an SDK other than global.json's", "ARG DOTNET_SDK=", "ARG DOTNET_SDK=9.0.100\nARG UNUSED=", "while compiler/global.json pins"),
    ("ci/Dockerfile", "the SDK used unchecked", '/tmp/sdk.tar.gz" | sha512sum -c -', '/tmp/sdk.tar.gz" | cat', "ARG DOTNET_SHA512"),
    ("ci/Dockerfile", "gh used unchecked", '/tmp/gh.tar.gz" | sha256sum -c -', '/tmp/gh.tar.gz" | cat', "ARG GH_SHA256"),
    ("ci/Dockerfile", "the LLVM key used unchecked", 'grep -qx "fpr:::::::::$LLVM_KEY:"', 'true', "ARG LLVM_KEY"),
    ("ci/Dockerfile", "a short hash of the SDK", "ARG DOTNET_SHA512=", "ARG DOTNET_SHA512=ab\nARG UNUSED=", "ARG DOTNET_SHA512"),
    ("ci/Dockerfile", "no major release of LLVM", "ARG LLVM_MAJOR=", "ARG LLVM_MAJOR=latest\nARG UNUSED=", "ARG LLVM_MAJOR must be a major release"),
    ("ci/Dockerfile", "no clang of the major", " clang-$LLVM_MAJOR llvm", " clang llvm", "must install clang-$LLVM_MAJOR"),
    ("ci/Dockerfile", "no tools of LLVM", " llvm-$LLVM_MAJOR lib", " lib", "must install llvm-$LLVM_MAJOR"),
    ("ci/Dockerfile", "no runtimes of clang", " libclang-rt-$LLVM_MAJOR-dev", "", "must install libclang-rt-$LLVM_MAJOR-dev"),
    ("ci/Dockerfile", "no linker for another machine", " lld-$LLVM_MAJOR", "", "must install lld-$LLVM_MAJOR"),
    ("compiler-arm.yml", "an edit re-runs the Arm job", "ready_for_review]", "ready_for_review, edited]", "pull_request types"),
    ("compiler-arm.yml", "a floating runner image", "runs-on: ubuntu-24.04-arm", "runs-on: ubuntu-latest", "runner image"),
    ("compiler-arm.yml", "the job can be skipped", "  compiler-arm:\n    runs-on:", "  compiler-arm:\n    if: github.actor != 'x'\n    runs-on:",
     "may be skipped"),
    ("compiler-arm.yml", "a write token", "  contents: read\n", "  contents: write\n", "permissions"),
    ("compiler-arm.yml", "a second job of its own", "\njobs:\n", "\njobs:\n" + PLAIN_JOB.replace("ubuntu-24.04", "ubuntu-24.04-arm"),
     "jobs must be exactly [compiler-arm]"),
    ("compiler-arm.yml", "the archive unpacked unchecked", '          echo "$LLVM_SHA256  $archive" | sha256sum -c -\n', "",
     "installs the pinned LLVM"),
    ("compiler-arm.yml", "an LLVM of another major than the compiler's", 'LLVM_VERSION: "23.1.4"', 'LLVM_VERSION: "22.1.8"', "pins LLVM"),
    ("compiler-arm.yml", "a hash that is no SHA-256", 'LLVM_SHA256: "0975f753', 'LLVM_SHA256: "0975f75', "LLVM_SHA256 must be"),
    ("compiler-arm.yml", "a cache keyed by another release", "key: llvm-23.1.4-", "key: llvm-23.1.3-", "one cache of the archive"),
    ("compiler-arm.yml", "the gate runs without its Arm call", "run: python3 tools/compiler_gate.py --arm", "run: python3 tools/compiler_gate.py",
     "must be the compiler step"),
    ("compiler-windows.yml", "an edit re-runs the compiler job", "ready_for_review]", "ready_for_review, edited]", "pull_request types"),
    ("compiler-windows.yml", "Ready no longer runs the compiler job", "reopened, ready_for_review]", "reopened]", "pull_request types"),
    ("compiler-windows.yml", "a path filter", "    branches: [main]\n", "    branches: [main]\n    paths: ['compiler/**']\n", "path filter"),
    ("compiler-windows.yml", "another trigger", "    branches: [main]\n", "    branches: [main]\n  workflow_dispatch:\n", "triggers are"),
    ("compiler-windows.yml", "pushes to another branch count as main", "    branches: [main]\n", "    branches: [main, next]\n", "push must be limited"),
    ("compiler-windows.yml#windows", "the job can be skipped", "    runs-on:", "    if: github.actor != 'x'\n    runs-on:",
     "may be skipped"),
    ("compiler-windows.yml", "a floating runner image", "runs-on: windows-2025", "runs-on: windows-latest", "runner image"),
    ("compiler-windows.yml", "the Linux label on the Windows job", "runs-on: windows-2025", "runs-on: ubuntu-24.04", "runner image"),
    ("compiler-windows.yml", "an action by tag", "actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1", "actions/checkout@v7", "not pinned"),
    ("compiler-windows.yml#windows", "no timeout", "    timeout-minutes: 50\n", "", "no timeout"),
    ("compiler-windows.yml", "a write token", "  contents: read\n", "  contents: write\n", "permissions"),
    ("compiler-windows.yml", "a wider token", "  contents: read\n", "  contents: read\n  pull-requests: read\n", "permissions"),
    ("compiler-windows.yml", "a second job of its own", "\njobs:\n", "\njobs:\n" + PLAIN_JOB.replace("ubuntu-24.04", "windows-2025"),
     "jobs must be exactly [windows, compiler-windows]"),
    ("compiler-windows.yml", "the token stays in the checkout", "persist-credentials: false", "persist-credentials: true", "persist-credentials"),
    ("compiler-windows.yml", "no checkout", "      - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1  # v7.0.1\n        with:\n"
     "          persist-credentials: false\n", "", "exactly one checkout"),
    ("compiler-windows.yml", "no SDK step", SDK, "", "SDK step"),
    ("compiler-windows.yml", "a second SDK step", SDK, SDK + SDK, "SDK step"),
    ("compiler-windows.yml", "the SDK step takes a version typed here", "          global-json-file: compiler/global.json\n",
     "          dotnet-version: 10.0.x\n", "SDK step"),
    ("compiler-windows.yml", "an LLVM of another major than the compiler's", 'LLVM_VERSION: "23.1.4"', 'LLVM_VERSION: "22.1.8"', "pins LLVM"),
    ("compiler-windows.yml", "a cache keyed by another release", "key: llvm-23.1.4-", "key: llvm-23.1.3-", "one cache of the archive"),
    ("compiler-windows.yml", "no cache of the archive", LLVM_CACHE_STEP, "", "one cache of the archive"),
    ("compiler-windows.yml", "the archive unpacked unchecked",
     '          if ((Get-FileHash -Algorithm SHA256 $archive).Hash -ne $env:LLVM_SHA256) { throw "$name is not the archive LLVM_SHA256 pins" }\n',
     "", "installs the pinned LLVM"),
    ("compiler-windows.yml", "a hash that is no SHA-256", 'LLVM_SHA256: "1a3f2f99', 'LLVM_SHA256: "1a3f2f9', "LLVM_SHA256 must be"),
    ("compiler-windows.yml", "a third variable in the install's env", '          LLVM_VERSION: "23.1.4"\n',
     '          LLVM_VERSION: "23.1.4"\n          LLVM_DIR: llvm\n', "install's env must be exactly"),
    ("ci/Dockerfile", "an LLVM major other than the compiler's", "ARG LLVM_MAJOR=23", "ARG LLVM_MAJOR=22", "pins LLVM"),
    ("compiler-windows.yml", "the gate runs with a flag", "run: python tools/compiler_gate.py --part $env:PART", "run: python tools/compiler_gate.py --self-test",
     "must be the compiler step"),
    ("compiler-windows.yml", "a swallowed failure", "compiler_gate.py --part $env:PART", "compiler_gate.py --part $env:PART || true",
     "must be the compiler step"),
    ("compiler-windows.yml", "a second variable in the env of the compiler step", LEG_ENV, LEG_ENV + "          DOTNET_ROOT: x\n", "env must be exactly"),
    ("compiler-windows.yml", "a shell of its own", COMPILER_STEP, COMPILER_STEP + "        shell: bash\n", "own shell or working directory"),
    ("compiler-windows.yml", "a step that can be skipped", COMPILER_STEP, COMPILER_STEP + "        if: always()\n", "step that may be skipped"),
    ("compiler-windows.yml", "continue-on-error", COMPILER_STEP, COMPILER_STEP + "        continue-on-error: true\n", "uses continue-on-error"),
    ("compiler-windows.yml", "a secret in the compiler job", LEG_ENV, LEG_ENV + "          KEY: ${{ secrets.DEPLOY_KEY }}\n", "a secret is read"),
    ("compiler-windows.yml", "a part less", "part: [fenced, stages, beside, rest]", "part: [fenced, stages, beside]", "exactly the parts of the suite"),
    ("compiler-windows.yml", "every leg runs one part", "PART: ${{ matrix.part }}", "PART: rest", "the part of its leg"),
    ("compiler-windows.yml", "a red part skips the verdict", "    if: always()\n", "", "must have the `if` always()"),
    ("compiler-windows.yml", "a matrix on the verdict", "    if: always()\n", "    if: always()\n    strategy:\n      matrix:\n        n: [1, 2]\n", "job compiler-windows has a `strategy`"),
    ("compiler-windows.yml", "the verdict waits for no part", "    needs: [windows]\n", "", "must need exactly"),
    ("compiler-windows.yml", "a verdict typed by hand", "SUITE: ${{ needs.windows.result }}", "SUITE: success", "needs SUITE from"),
    ("compiler-windows.yml", "a swallowed verdict", '[ "$SUITE" = success ]', '[ "$SUITE" = success ] || true', "must be the verdict step"),
    ("review.yml", "a service beside the review", "    timeout-minutes: 90\n",
     "    timeout-minutes: 90\n    services:\n      cache:\n        image: redis\n", "container or beside services"),
    ("review.yml", "an optional pull request number", "        required: true\n", "        required: false\n", "must be required"),
    ("review.yml", "the review step runs with a flag", "tools/review/review.py'", "tools/review/review.py --local'", "must be the review step"),
    ("review.yml", "the review step does not know its pull request", "          PR_NUMBER: ${{ github.event.pull_request.number || inputs.pr }}\n", "",
     "the review step needs PR_NUMBER"),
    ("review.yml", "a second job of its own", "\njobs:\n", "\njobs:\n" + PLAIN_JOB, "jobs must be exactly [review-run]"),
    ("release.yml", "a push starts it", "  workflow_dispatch:\n", "  push:\n    branches: [main]\n  workflow_dispatch:\n", "triggers must be exactly"),
    ("release.yml", "every pull request starts it", "    paths:\n      - .github/workflows/release.yml\n      - tools/release.py\n      - compiler/kz/project.kz\n      - LICENSE\n", "    types: [opened]\n", "triggers must be exactly"),
    ("release.yml", "a dispatch without its version", "        required: true\n", "        required: false\n", "must name the version"),
    ("release.yml", "a version nobody typed", "        type: string\n", "        type: string\n        default: 0.1.0\n", "must name the version"),
    ("release.yml", "every job may write", "permissions:\n  contents: read\n", "permissions:\n  contents: write\n", "permissions must be exactly"),
    ("release.yml#windows-x86-64", "a build that may write", "    runs-on: windows-2025\n", "    runs-on: windows-2025\n    permissions:\n      contents: write\n", "sets its own permissions"),
    ("release.yml#publish", "a wider token where it publishes", "      attestations: write\n", "      attestations: write\n      packages: write\n", "must have exactly the permissions"),
    ("release.yml#publish", "a red build that publishes", "    if: github.event_name == 'workflow_dispatch'\n", "    if: always() && github.event_name == 'workflow_dispatch'\n", "`publish` alone has one, exactly"),
    ("release.yml#publish", "a pull request that publishes", "    if: github.event_name == 'workflow_dispatch'\n", "", "`publish` alone has one, exactly"),
    ("release.yml#publish", "a system nobody waits for", "linux-arm64, windows-x86-64]", "linux-arm64]", "the job publish must need exactly"),
    ("release.yml#linux-arm64", "a build that waits for no check", "    needs: [ready]\n", "", "the job linux-arm64 must need exactly"),
    ("release.yml#windows-x86-64", "a build that can be skipped", "    needs: [ready]\n", "    needs: [ready]\n    if: github.actor != 'x'\n", "`publish` alone has one, exactly"),
    ("release.yml", "a second job of its own", "\njobs:\n", "\njobs:\n" + PLAIN_JOB, "jobs must be exactly"),
    ("release.yml#linux-x86-64", "another image than the gates'", "kurz-ci@sha256:ed51", "kurz-ci@sha256:ed52", "must run in the image of gates.yml"),
    ("release.yml#linux-arm64", "the build of another system", "--build linux-arm64", "--build linux-x86-64", "must be the build step"),
    ("release.yml#linux-x86-64", "a swallowed failure of a build", "--build linux-x86-64", "--build linux-x86-64 || true", "must be the build step"),
    ("release.yml#linux-x86-64", "a build that packed nothing", "          if-no-files-found: error\n", "          if-no-files-found: ignore\n", "must hand over what was packed"),
    ("release.yml#windows-x86-64", "an LLVM of another major than the compiler's", 'LLVM_VERSION: "23.1.4"', 'LLVM_VERSION: "22.1.8"', "pins LLVM"),
    ("release.yml#linux-arm64", "no SDK step", SDK, "", "SDK step"),
    ("release.yml#publish", "files that nobody attested", "          subject-path: release/*\n", "          subject-path: release/*.zip\n", "attest each of them"),
    ("release.yml#publish", "files of another run", "          merge-multiple: true\n", "          merge-multiple: true\n          run-id: 1\n", "take the files of this run"),
    ("release.yml#ready", "a check that is not told the event", "          EVENT: ${{ github.event_name }}\n", "          EVENT: pull_request\n", "the ready step's env must be exactly"),
    ("release.yml#ready", "a check that reads another commit", "          SHA: ${{ github.sha }}\n", "          SHA: main\n", "the ready step's env must be exactly"),
    ("release.yml#publish", "a release at another commit", "          SHA: ${{ github.sha }}\n", "          SHA: main\n", "the publish step's env must be exactly"),
    ("release.yml#publish", "the token stays in the checkout", "persist-credentials: false", "persist-credentials: true", "persist-credentials"),
    ("review.yml", "a second checkout", "      - name: Install pinned dependencies\n",
     "      - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1\n        with:\n"
     "          ref: ${{ github.event.repository.default_branch }}\n          persist-credentials: false\n"
     "      - name: Install pinned dependencies\n", "exactly one checkout"),
]


def self_test():
    with kit.scratch("lint-ci-") as base:  # every tree of the suite; a removal that fails is said, not raised
        return cases_in(base)


def cases_in(base):
    clang_cs = kit.read(os.path.join(kit.ROOT, CLANG_CS))
    pin = read_pin(clang_cs)
    facts = {"compiler-arm.yml": lambda text: arm_facts(text, pin), "compiler-windows.yml": lambda text: compiler_facts(text, pin), "gates.yml": gates_facts, "image.yml": image_facts,
             "release.yml": lambda text: release_facts(text, pin, kit.read(os.path.join(kit.ROOT, WORKFLOWS, "gates.yml"))), "review.yml": review_facts}
    real = {f: kit.read(os.path.join(kit.ROOT, WORKFLOWS, f)) for f in facts}
    global_json = kit.read(os.path.join(kit.ROOT, GLOBAL_JSON))
    facts[DOCKERFILE] = lambda text: dockerfile_facts(text, global_json, pin)
    real[DOCKERFILE] = kit.read(os.path.join(kit.ROOT, DOCKERFILE))
    cases = [(f"the real {f} is clean", not facts[f](real[f]), facts[f](real[f])) for f in facts]
    cases.append(("the compiler's pin is read from its line", pin is not None and pin > 0, pin))
    cases.append(("a Clang.cs without its pin line names no major", read_pin(clang_cs.replace("public const int PinnedMajor", "public const int Major")) is None, ""))
    other = compiler_facts(real["compiler-windows.yml"], (pin or 0) + 1)
    cases.append(("compiler-windows.yml: a compiler that pins another major than the job installs", any("pins LLVM" in e for e in other), other))
    other = dockerfile_facts(real[DOCKERFILE], global_json, (pin or 0) + 1)
    cases.append(("ci/Dockerfile: a compiler that pins another major than the image's", any("pins LLVM" in e for e in other), other))
    no_sdk = dockerfile_facts(real[DOCKERFILE], "{}", pin)
    late = compiler_facts(real["compiler-windows.yml"].replace(LLVM_CACHE_STEP, "").replace(SDK, LLVM_CACHE_STEP + SDK), pin)
    cases.append(("compiler-windows.yml: the cache after the install", any("one cache of the archive before the install" in e for e in late), late))
    cases.append(("ci/Dockerfile: a global.json that names no SDK is an error", any("names no SDK version" in e for e in no_sdk), no_sdk))
    for where, case, old, new, needle in MUTATIONS:
        fname, _, job = where.partition("#")
        before, lines, after = job_lines(real[fname], job) if job else ("", real[fname], "")
        if lines.count(old) != 1:
            cases.append((f"{fname}: {case}", False, f"anchor occurs {lines.count(old)} times, expected 1"))
            continue
        errors = facts[fname](before + lines.replace(old, new) + after)
        cases.append((f"{fname}: {case}", any(needle in e for e in errors), errors))
    cases.append(("garbage is not a workflow", any("cannot be read" in e for e in gates_facts("jobs: [")), ""))
    cases.append(("YAML without jobs is not a workflow", any("cannot be read" in e for e in gates_facts("on: push\n")), gates_facts("on: push\n")))
    twice = review_facts(real["review.yml"].replace("  statuses: write\n", "  statuses: write\n  contents: write\n"))
    cases.append(("a key that occurs twice is refused, not read as its last value", any("occurs twice" in e for e in twice), twice))

    def tree(files, image=True, pin=True):
        root = tempfile.mkdtemp(dir=base)
        os.makedirs(os.path.join(root, WORKFLOWS))
        written = [(os.path.join(WORKFLOWS, fname), real.get(fname, real["gates.yml"])) for fname in files]
        for rel, text in written + [(CLANG_CS, clang_cs if pin else "")] + ([(DOCKERFILE, real[DOCKERFILE]), (GLOBAL_JSON, global_json)] if image else []):
            os.makedirs(os.path.dirname(os.path.join(root, rel)), exist_ok=True)
            with open(os.path.join(root, rel), "w", encoding="utf-8", newline="\n") as f:
                f.write(text)
        return root

    for name, root, needle in [("lint: the real workflows are clean", tree(FILES), None),
                               ("lint: a workflow without facts is unchecked configuration", tree(FILES + ["extra.yml"]), "without facts"),
                               ("lint: a missing workflow is an error", tree(["gates.yml"]), "review.yml: cannot be read"),
                               ("lint: a missing Dockerfile is an error", tree(FILES, image=False), "cannot be read with"),
                               ("lint: a compiler without its pin is an error", tree(FILES, pin=False), "names no PinnedMajor"),
                               ("lint: no workflows directory is an error", tempfile.mkdtemp(dir=base), "cannot be listed")]:
        errors, read = lint(root)
        cases.append((name, any(needle in e for e in errors) if needle else not errors, errors))
        if needle is None:
            cases.append(("lint: the count on the clean tree is of every workflow, so a capped count shows", read == len(FILES), read))
        if needle and "review.yml" in needle:
            cases.append(("lint: the count is of the workflows read, not of the ones expected", read == 1, read))
    good = [[], ["--self-test"]]
    odd = [["--help"], ["-h"], ["--slef-test"], [".github"], ["--self-test", "--self-test"], ["--self-test", "-v"]]
    cases.append(("call: no argument and --self-test are its calls, each alone; --help, -h, a mistyped option, a positional "
                  "argument and a second argument are not",
                  [calls.understood(a, CALLS) for a in good] == list(CALLS) and not any(calls.understood(a, CALLS) for a in odd),
                  ([calls.understood(a, CALLS) for a in good], [a for a in odd if calls.understood(a, CALLS)])))
    return kit.report(cases)


# the calls this tool takes, each alone; any other is refused before anything runs (tools/calls.py)
CALLS = {"lint": (), "self-test": ("--self-test",)}


if __name__ == "__main__":
    if calls.refused(sys.argv[1:], CALLS, "tools/lint_ci.py"):
        sys.exit(calls.REFUSED)
    if "--self-test" in sys.argv:
        sys.exit(self_test())
    errors, read = lint(kit.ROOT)
    for e in errors:
        print("ERROR:", e)
    print(f"ci lint: {read} workflows read, {len(errors)} errors")
    sys.exit(1 if errors else 0)
