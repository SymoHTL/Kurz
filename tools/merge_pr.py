#!/usr/bin/env python3
"""The one allowed way a pull request reaches main, and the check that the server-side merge rules
are on. The merge button stays open to anyone who may write: it gets the ruleset's checks and
skips what only this tool adds (HAZARD #14).

  merge_pr.py <pr> <full head sha> [--dry-run]
  merge_pr.py <pr> <full head sha> --over-red <pr>@<full head sha>=<check>[,<check>]
  merge_pr.py --assert-settings      the live ruleset equals tools/ruleset.json and is active
  merge_pr.py --apply-settings       create or update that ruleset (owner-approved, once)
  merge_pr.py --delete-branch <merged pr> [--dry-run]
                                     retarget the open pull requests whose base is its branch, then delete it

A merge needs: the exact head that was looked at; an open pull request into the default branch that
is not a Draft, not behind its base (at the review cap the refusal says whether the round converged
on every file of the head, and so what taking the base costs: taking_main) and has no auto-merge
armed; every review thread resolved, and
resolved by the edit or, on tool, workflow or hook code, the reply that answers it, or, on a pull
request at the cap of review rounds (kit.ROUND_CAP), the reply that moves it to the collection ticket
(tools/pr_gates.py);
every required check of the ruleset `success` on that head;
merge rules on the server that are what tools/ruleset.json says, every one of them read: a setting
this token cannot read refuses the merge; a title and a description the title gate accepts, because
this tool writes them into the commit on main.

--over-red is the gate-flip: it needs the owner's approval to merge THIS head with THESE checks not green. The
ruleset is switched off for the one merge, restored on every exit path and read back. While it is
off nothing on the server holds any pull request or any push to main: the checks and the threads
are read again once it is off, and a change that second reading finds merges nothing; a change
between the second reading and the moment the ruleset is restored is caught by nobody, which is why
nothing else may merge or push meanwhile (a judgment step, HAZARD #27). Exit 3 means the
ruleset was not read back as active, so it may still be off, until someone reads it back and
switches it on; so the approval is per item and never standing, except at the review cap: a pull
request that has had its kit.ROUND_CAP review rounds carries the owner's approval
to merge over red at the head the round at the cap reviewed, when that round completed, for the check `review` and
for `gates` when `pr-findings` is its one FAIL; any other red check needs the owner's approval for
that head. The caller states it like any other approval and checks those conditions (a judgment step,
CLAUDE.md, the over-red rule): the tool reads none of them. The tool cannot
verify the approval: it is the caller's statement (HAZARD #3), and the record says so. The waiver
lets through only what it names:
- it names a pull request and a head; another pull request is refused, another head voids it;
- a name waives a required check that failed, was skipped or never reported on this head; a check
  nobody named still blocks;
- a name that waives nothing (a passing check, an unknown name) stops the run, so a typo cannot
  print as a waiver;
- a check that is still running is never waived: its result is coming and nobody has read it;
- unresolved threads are never waived.
A check run counts only when the app the ruleset pins reported it, and a commit status only when
its creator is the login that app posts as (the Actions bot); that the ruleset accepts a status the
Actions bot posted was seen on 2026-10-07, when the head of pull request K22 was mergeable on its
`review` status alone (#5); whether it would refuse one from another creator has not been seen.
The statuses are read from the list endpoint, the one that names the creator: the
combined status drops it (knowledge/the-combined-status-drops-the-creator.md). Both required
checks are pinned to the app every workflow run of this repository reports as, so `review` proves
that a workflow run of this repository posted it, not which one (HAZARD #11).

--delete-branch deletes the head branch of a merged pull request through the forge. The forge closes
every open pull request whose base is a branch deleted outside its own merge flow
(knowledge/a-deleted-branch-closes-the-pull-requests-on-it.md), so every such pull request first gets
the merged pull request's base as its own, which keeps a chain in its order, and the list is read
again: a pull request that still has the branch as its base refuses the deletion. A pull request
that is not merged, a branch of another repository, and a branch that holds commits the merge did
not take are refused; a branch that is already deleted is no error. The branch's head and each old
base are printed before the first write, so that each write is undone by one command.

A write whose answer cannot be read, that ran out of time, or that ended in an answer nobody
expected may have landed. It is never reported as refused: the state is read back, the ruleset is
restored and read back, and the exit code says what is known.

Exit codes: 0 merged (or dry run that would merge, or settings as expected, or the branch deleted
or already deleted); 1 refused; 2 usage;
3 GATE NOT RESTORED: the ruleset was not read back as active and may still be off, so read it back
and switch it on by hand; it outranks every other code, and the lines above it say what became of
the merge; 4 merge state unknown, look at the pull request
before doing anything else (for --delete-branch: the bases or the branch are not known, look at the
pull requests it named and at the branch); 5 settings: nothing wrong in what this token could read, and at least
one setting NOT CHECKED; 6 merged over red, but the record of the waiver could not be posted: post
it on the pull request by hand."""
import contextlib
import io
import json
import os
import re
import sys
import time
from urllib.parse import quote

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit  # noqa: E402
import pr_gates  # noqa: E402

RULESET_FILE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "ruleset.json")
NOT_GREEN = {"failed", "skipped", "absent"}


def ruleset():
    with open(RULESET_FILE, encoding="utf-8") as f:
        return json.load(f)


def required(rules):
    """{context: the app pinned to report it, or None} of the required checks."""
    for rule in rules["rules"]:
        if rule["type"] == "required_status_checks":
            return {c["context"]: c.get("integration_id") for c in rule["parameters"]["required_status_checks"]}
    return {}


# A commit status names its creator, not an app. The one app a context is pinned to here is GitHub
# Actions, whose workflow runs post statuses as this login; a status from any other creator does
# not satisfy a pinned context, whatever its name says. The list of statuses
# (`commits/{sha}/statuses`) names the creator; the combined status (`commits/{sha}/status`) drops
# it, so a status read from there never matched the poster and the context read as absent, on the
# first head with a real `review` status (2026-10-07). The list holds every status posted for the
# head, newest first across all contexts; the tool reads the first page (100 entries) and, of the
# context's statuses there from the pinned poster, the newest counts; a newer one from another
# creator is ignored, and a context with no status of the poster on that page reads as absent,
# which holds the merge.
STATUS_POSTERS = {15368: "github-actions[bot]"}


def head_states(repo, head, contexts, told=None):
    """The state of every required context on one head, from its check runs and its list of
    statuses (context_states, which fills `told`)."""
    runs = kit.gh_json(f"repos/{repo}/commits/{head}/check-runs?per_page=100")["check_runs"]
    statuses = kit.gh_json(f"repos/{repo}/commits/{head}/statuses?per_page=100")
    return context_states(contexts, runs, statuses, told)


def context_states(contexts, check_runs, statuses, told=None):
    """{context: success | failed | skipped | running | absent} on one head. A context that both a
    check run and a commit status report must be green in both. The newest check run of a name
    counts, and only one from the app pinned for that context; of the statuses of the context from
    the login that app posts as (STATUS_POSTERS) the newest counts, and a newer one from another
    creator is ignored: with the ruleset off, this reading is all that holds a check nobody waived.
    The check `gates` begins once the jobs it reads ended (kit.GATES_READS; a leg of a matrix is `suite (rest)`), so
    where one of them ended after the newest `gates` began, or is at work, or there is no `gates`, a run whose end
    nobody has read is under way: running, whatever an older run of the head ended with. An older run can end after a
    newer one began, an edit of the description being a run, so the newest check suite alone counts, one for each run.
    The times say it and not the ids: a re-run of the failed jobs alone makes the new `gates` first and the copies of
    the jobs that had ended after it, which keep their times (issue K1366).
    A dict passed as `told` gets the status that counts, by context, for what its description says."""
    states = {}
    for ctx, app in contexts.items():
        seen = []
        runs = [r for r in check_runs if r["name"] == ctx and (app is None or (r.get("app") or {}).get("id") == app)]
        before = [r for r in check_runs if ctx == "gates" and r["name"].split(" (")[0] in kit.GATES_READS and (app is None or (r.get("app") or {}).get("id") == app)]
        if runs or before:
            suites = [(r.get("check_suite") or {}).get("id", 0) if before else 0 for r in runs + before]
            newest = [r for r, suite in zip(runs + before, suites) if suite == max(suites)]
            run = max((r for r in newest if r in runs), key=lambda r: r["id"], default=None)
            seen.append("running" if run is None or run["status"] != "completed" or
                        any((r["completed_at"] or "~") > run["started_at"] for r in newest if r in before) else  # "~": a job at work has no end
                        {"success": "success", "skipped": "skipped"}.get(run["conclusion"], "failed"))
        poster = STATUS_POSTERS.get(app)  # None: no pinned app, or a pinned app whose login this tool does not know
        posts = [s for s in statuses if s["context"] == ctx and (app is None or (poster is not None and (s.get("creator") or {}).get("login") == poster))]
        if posts:
            post = max(posts, key=lambda s: s["id"])
            seen.append({"success": "success", "pending": "running"}.get(post["state"], "failed"))
            if told is not None:
                told[ctx] = post
        states[ctx] = next((s for s in ("running", "failed", "skipped") if s in seen), "success" if seen else "absent")
    return states


# The description of the status `review` that tools/review/review.py posts when a run completed: "review completed:
# <summary>" when every batch converged, "review completed, NOT converged on <N> files: <summary>" when one stopped at
# the pass cap. The cache stores only the files of a batch that converged, so it answers no file of the second kind.
ROUND_TOLD = re.compile(r"review completed(?:, NOT converged on (\d+) files)?: ")
OWNERS_CHOICE = ("makes the review of the new head end as `cap` before any pass, and the merge needs the owner's choice: "
                 "a paid round, over red at the new head, or hold")


def taking_main(rounds, post, base):
    """What a pull request at the review cap pays to take `base`, from the status `review` that counts on its
    head (`post`, as context_states tells it, or None), or None below the cap. Taking `base` is no round only
    where the round converged on every file (CLAUDE.md, the rule "A pull request gets at most one review
    round"); a head the status does not show so, read in neither form, pending, failed or with no status, is
    not known to have converged and is told what one that did not converge is told: unchecked never looks clean."""
    if rounds < kit.ROUND_CAP:
        return None
    read = ROUND_TOLD.match(post.get("description") or "") if post and post["state"] == "success" else None
    if read and read.group(1) is None:
        return (f"the round at the cap converged on every file of this head: a merge of {base} replays from the cache, "
                f"as no round, where {base} changed none of the pull request's files and none of the reviewer's code and rules "
                f"and the title and the description are as the round read them; otherwise taking {base} {OWNERS_CHOICE} "
                f"(knowledge/a-review-the-cache-answers-is-no-round.md)")
    if read:
        return (f"the round at the cap did not converge on {read.group(1)} files of this head, which its note "
                f"\"Automated review did not converge\" names and the cache does not answer: taking {base} {OWNERS_CHOICE}")
    what = f"review is {post['state']}: {(post.get('description') or '')[:100]!r}" if post else "no review status from its poster"
    return f"whether the round at the cap converged on every file of this head is not known ({what}): taking {base} {OWNERS_CHOICE}"


def parse_waiver(spec):
    m = re.fullmatch(r"(\d+)@([0-9a-f]{40})=([\w ./-]+(?:,[\w ./-]+)*)", spec or "")
    return (int(m.group(1)), m.group(2), [j.strip() for j in m.group(3).split(",")]) if m else None


def decide(number, sha, pr, default_branch, states, thread_errors, behind_by, waiver, costs=None):
    """(verdict, reasons, waived): verdict is merge, over-red or refuse; waived is what the waiver
    really covered, as [(check, state)]. `costs` is what taking the base costs at the review cap
    (taking_main), told with the refusal of a branch behind it."""
    reasons = []
    if not re.fullmatch(r"[0-9a-f]{40}", sha or ""):
        return "refuse", ["need the full 40-character head sha"], []
    if pr["head"]["sha"] != sha:
        reasons.append(f"the head is {pr['head']['sha'][:8]}, not the {sha[:8]} that was looked at")
    if pr["state"] != "open":
        reasons.append("the pull request is not open")
    if pr["draft"]:
        reasons.append("the pull request is a Draft")
    if pr["base"]["ref"] != default_branch:
        reasons.append(f"the base is {pr['base']['ref']}, not {default_branch}: retarget it first")
    if pr.get("auto_merge"):
        reasons.append("auto-merge is armed: it would fire on whatever the head is")
    if behind_by:
        reasons.append(f"the branch is {behind_by} commits behind {default_branch}: {costs or 'update it and let the checks run'}")
    reasons += thread_errors
    if not states:
        reasons.append("the ruleset names no required checks: nothing would be verified")
    reasons += [f"{ctx} is still running: nobody has read its result" for ctx, s in states.items() if s == "running"]

    waived, named = [], []
    if waiver:
        w_number, w_sha, named = waiver
        if w_number != number:
            return "refuse", [f"the waiver names pull request {w_number}, this run merges {number}"], []
        if w_sha != pr["head"]["sha"]:
            return "refuse", [f"the waiver was given for head {w_sha[:8]}; the head is now {pr['head']['sha'][:8]}, so it is void"], []
        for name in named:
            if name not in states:
                reasons.append(f"waiver: {name!r} waives nothing: it is not a required check ({', '.join(states)})")
            elif states[name] == "success":
                reasons.append(f"waiver: {name!r} waives nothing: it passed on this head")
            elif states[name] in NOT_GREEN:
                waived.append((name, states[name]))
    reasons += [f"{ctx} is {s} on this head" + ("" if waiver else ": fix it, or the owner approves this item (--over-red)")
                for ctx, s in states.items() if s in NOT_GREEN and ctx not in named]
    if reasons:
        return "refuse", reasons, []
    return ("over-red" if waived else "merge"), [], waived


def compare_rules(expected, live_rules):
    """Errors when the rules active on the default branch do not carry what tools/ruleset.json says.
    live_rules is the answer of `rules/branches/<branch>`, which lists active rulesets only. A
    parameter the server carries and the file does not name is an error too: the forge adds
    parameters with defaults of its own, and a default nobody looked at is an unchecked merge rule."""
    errors = []
    by_type = {r["type"]: r for r in live_rules}
    for rule in expected["rules"]:
        live = by_type.get(rule["type"])
        if not live:
            errors.append(f"rule {rule['type']} is not active on the default branch")
            continue
        wanted, carried = rule.get("parameters") or {}, live.get("parameters") or {}
        for key, want in wanted.items():
            got = carried.get(key)
            if key == "required_status_checks":
                want, got = sorted(map(json.dumps, want)), sorted(json.dumps({k: c.get(k) for k in ("context", "integration_id")}) for c in got or [])
            if got != want:
                errors.append(f"rule {rule['type']}: {key} is {got}, expected {want}")
        errors += [f"rule {rule['type']}: the server carries {key} = {json.dumps(carried[key])}, which tools/ruleset.json does not name: "
                   f"decide it and pin it there" for key in sorted(set(carried) - set(wanted))]
    errors += [f"the server carries a rule {t}, which tools/ruleset.json does not name: decide it and name it there"
               for t in sorted(set(by_type) - {r["type"] for r in expected["rules"]})]
    return errors


def settings_errors(expected, info, live_rules, rulesets, detail):
    """(errors, notes) from what the forge answered: the repository, the rules active on its default
    branch, the list of rulesets, and detail(id) -> one ruleset in full. A field this token cannot
    read becomes a NOT CHECKED note, never a pass. The rules are compared for the one ruleset the
    file names: the same ruleset whose enforcement and bypass list are read. A rule that another
    ruleset puts on the default branch is an error, because nobody defined it here."""
    errors, notes = [], []
    if "allow_auto_merge" not in info:
        notes.append("auto-merge setting NOT CHECKED: this token cannot read it (an admin run checks it)")
    elif info["allow_auto_merge"]:
        errors.append("auto-merge is allowed in the repository settings")
    mine = [r for r in rulesets if r["name"] == expected["name"]]
    if len(mine) != 1:
        return errors + [f"{len(mine)} rulesets are named {expected['name']!r}, expected 1"], notes
    errors += compare_rules(expected, [r for r in live_rules if r.get("ruleset_id") == mine[0]["id"]])
    others = sorted({str(r.get("ruleset_id")) for r in live_rules if r.get("ruleset_id") != mine[0]["id"]})
    if others:
        errors.append(f"other rulesets put rules on the default branch too (ruleset {', '.join(others)}): "
                      f"tools/ruleset.json is the one definition of the merge rules")
    one = detail(mine[0]["id"])
    if one.get("enforcement") != "active":
        errors.append(f"the ruleset is {one.get('enforcement')}, not active")
    if "bypass_actors" not in one:
        notes.append("bypass list NOT CHECKED: this token cannot read it (an admin run checks it)")
    elif one["bypass_actors"]:
        errors.append("the ruleset has bypass actors; nobody may bypass the merge checks")
    return errors, notes


def settings_exit(errors, notes):
    """An error is red. A setting that could not be read is its own exit code, never the 0 of a pass."""
    return 1 if errors else kit.PARTLY if notes else 0


def find_ruleset(repo):
    name = ruleset()["name"]
    found = [r for r in kit.gh_json(f"repos/{repo}/rulesets") if r["name"] == name]
    if len(found) != 1:
        raise kit.Refused(f"{len(found)} rulesets are named {name!r}, expected 1")
    return found[0]["id"]


# What a call to the forge can end in besides its answer: a refusal, no answer, or an answer that
# is not what the code expects. After a write each of them goes through the read-backs.
ANSWER_ERRORS = (kit.Refused, LookupError, ValueError, TypeError, AttributeError)


def send(path, payload, method="PUT"):
    """One write to the forge, and its answer as an object. An answer that cannot be read, and a
    5xx, is kit.Unanswered, not a refusal: the write may have landed (kit.gh_send)."""
    answer = kit.gh_send(method, path, payload)
    if not isinstance(answer, dict):
        raise kit.Unanswered(f"gh api -X {method} {path}: the answer is not an object")
    return answer


def by_id(threads, which):
    """{id: thread}. A thread without an id, or two threads with one, cannot be compared by id and
    refuse the reading, so that the comparison below never passes over a thread."""
    ids = [t.get("id") for t in threads]
    if None in ids or len(set(ids)) != len(ids):
        raise kit.Refused(f"the threads {which} hold one without an id, or two with one id: the readings cannot be compared")
    return dict(zip(ids, threads))


def drift(states, threads, now_states, now_threads):
    """What a second reading finds changed since the one the decision judged: the checks as
    head_states reads them and the threads as pr_gates.fetch_threads lists them, each compared with
    the same kind of value the decision read. With the ruleset off for an over-red merge nothing on
    the server holds the merge, so a check or a thread that changed before the second reading
    refuses it; what changes after it is caught by nobody. The threads are compared by id, so the
    same threads in another order are no change, and a thread that changed state without a change
    of count is named by its id."""
    changed = [f"the checks are now {now_states}, the decision read {states}"] if now_states != states else []
    was, now = by_id(threads, "the decision read"), by_id(now_threads, "the second reading found")
    if was != now:
        differ = sorted(str(i) for i in set(was) | set(now) if was.get(i) != now.get(i))
        changed.append(f"the threads changed: {len(threads)} read for the decision, {len(now_threads)} now; "
                       f"{len(differ)} added, gone or changed: {', '.join(differ[:10])}"
                       + (f" and {len(differ) - 10} more" if len(differ) > 10 else ""))
    return changed


class Drift(kit.Refused):
    """The second reading found a change since the decision: the merge is refused, and the reading
    itself did not fail."""


def merge(repo, number, sha, pr, waived, states, threads):
    """Merge exactly `sha`. With a waiver the ruleset is off for the one call and restored on every path;
    once it is off, the checks and the threads are read again, and a change since `states` and
    `threads`, what the decision read, merges nothing."""
    payload = {"sha": sha, "merge_method": "squash", "commit_title": f"{pr['title']} (#{number})", "commit_message": pr["body"] or ""}
    gate = find_ruleset(repo) if waived else None
    record = ", ".join(f"`{name}` ({state})" for name, state in waived)
    landed, code, step, unknown = False, 0, "the merge call", False
    try:
        if gate:
            step = "switching the ruleset off"
            send(f"repos/{repo}/rulesets/{gate}", {"enforcement": "disabled"})
            step = "the second reading of the checks and the threads"
            changed = drift(states, threads, head_states(repo, sha, required(ruleset())), pr_gates.fetch_threads(repo, number))
            if changed:
                raise Drift("what the decision read has changed: " + "; ".join(changed))
            step = "the merge call"
        answer = send(f"repos/{repo}/pulls/{number}/merge", payload)
        if answer.get("merged") is not True:  # the status alone is not the merge
            raise kit.Refused(f"the forge answered without merged=true: {json.dumps(answer)[:200]}")
        landed = True
        print(f"merged {repo}#{number} at {sha}")
    except ANSWER_ERRORS as e:
        print(f"REFUSED: {e}. The merge was not sent; the approval is given again for the new state, or not at all"
              if isinstance(e, Drift) else f"{step} failed: {type(e).__name__}: {e}")
        # Only an answer of the forge that says no is a refusal. A call that died on the way
        # (a timeout, a 5xx, an answer nobody could read) may still land after the read-back.
        # A switch-off that failed, and a second reading that failed or found a change, sent no merge
        # call; what became of the ruleset is read back below.
        refused = step != "the merge call" or re.search(r"\(HTTP 4\d\d\)", str(e)) is not None
        try:  # a write that may have landed is never reported as a plain failure
            pull = kit.gh_json(f"repos/{repo}/pulls/{number}")
            merged, at = pull.get("merged") is True, (pull.get("head") or {}).get("sha")
            # the call named this head, so a merge at another head is somebody else's, not this one
            landed = merged and at == sha
            unknown = not merged and not refused
            code = 0 if landed else 4 if unknown else 1
            print("read back: the pull request IS merged" if landed
                  else f"read back: the pull request is merged at another head ({at}): not this merge, nothing is waived" if merged
                  else "read back: not merged")
        except ANSWER_ERRORS as again:
            print(f"the read-back failed too: {again}")
            unknown, code = True, 4
        if unknown:
            print("MERGE STATE UNKNOWN: the forge did not refuse the merge and it may still land. "
                  "Look at the pull request before doing anything else")
    finally:
        if gate:
            for attempt in (1, 2, 3):
                try:
                    send(f"repos/{repo}/rulesets/{gate}", {"enforcement": "active"})
                    break
                except ANSWER_ERRORS as e:  # the forge's answer decides what has to be done by hand
                    print(f"restoring the gate failed (attempt {attempt} of 3): {e}")
                    time.sleep(2)
            try:
                back = kit.gh_json(f"repos/{repo}/rulesets/{gate}").get("enforcement")
            except ANSWER_ERRORS as e:
                back = f"unreadable ({e})"
            print(f"gate read back: {back}")
            if back != "active":
                print("GATE NOT RESTORED: set the ruleset's enforcement back to active by hand NOW")
                code = 3
    if unknown and waived:
        print(f"If the merge landed, its waiver record is owed. Post on the pull request: waived on {sha}: {record}")
    if landed and waived:  # the record follows the merge, whatever became of the gate afterwards
        body = (f"Merged over red at `{sha}`. The caller of the merge tool stated the owner's approval for this pull request and "
                f"this head; the tool cannot verify that (HAZARD #3). Waived on this head: {record}.")
        try:
            send(f"repos/{repo}/issues/{number}/comments", {"body": body}, method="POST")
        except ANSWER_ERRORS as e:  # the comment is the only trace of what was waived on which head
            print(f"posting the waiver record failed: {e}")
            try:  # a write that may have landed is read back before it is called missing: posted twice is a record nobody trusts
                posted = any((c.get("body") or "") == body for c in kit.gh_pages(f"repos/{repo}/issues/{number}/comments?per_page=100"))
            except ANSWER_ERRORS as again:
                print(f"the record's read-back failed too: {again}")
                print(f"THE WAIVER RECORD MAY BE MISSING: look at the pull request, and only if it is not there post by hand: "
                      f"waived on {sha}: {record}")
                code = code or 6
            else:
                if posted:
                    print("read back: the waiver record IS on the pull request")
                else:
                    print(f"THE WAIVER RECORD IS MISSING (read back: not on the pull request), post it by hand: waived on {sha}: {record}")
                    code = code or 6
    return code


GONE = re.compile(r"\(HTTP 404\)")  # how gh ends a read of a reference that does not exist


def stacked_on(repo, branch):
    """The open pull requests whose base is `branch`, as the forge lists them."""
    return kit.gh_pages(f"repos/{repo}/pulls?state=open&base={quote(branch)}&per_page=100")


def delete_branch(repo, number, dry_run=False):
    """Delete the head branch of the merged pull request `number`, after each open pull request whose
    base it is has the merged pull request's base as its own (the docstring above). What fails before
    the first write escapes as a refusal; what fails after it is read back here, and the exit code
    says what is known."""
    pr = kit.gh_json(f"repos/{repo}/pulls/{number}")
    branch, target, merged_head = pr["head"]["ref"], pr["base"]["ref"], pr["head"]["sha"]
    if pr.get("merged") is not True:
        print(f"REFUSED: pull request #{number} is not merged: its branch {branch} is not deleted. Merge it with the merge tool first")
        return 1
    home, here = (pr["head"].get("repo") or {}).get("full_name"), pr["base"]["repo"]["full_name"]
    if home != here:
        print(f"REFUSED: the branch {branch} of pull request #{number} is in {home or 'a repository that is gone'}, not in {here}: nothing is deleted. "
              f"The branch is for its own repository to delete")
        return 1
    ref = f"repos/{repo}/git/ref/heads/{quote(branch)}"
    try:
        at = kit.gh_json(ref)["object"]["sha"]
    except kit.Refused as e:
        if not GONE.search(str(e)):
            raise
        print(f"branch {branch} is already deleted")
        return 0
    if at != merged_head:
        print(f"REFUSED: branch {branch} is at {at}, and pull request #{number} merged {merged_head}: "
              f"the branch holds commits the merge did not take, and it is not deleted. Read them with `git fetch origin {branch}` "
              f"and `git log {merged_head}..{at}`, and take them to a pull request of their own or ask the owner")
        return 1
    stacked = stacked_on(repo, branch)
    print(f"branch {branch} is at {at}; to put it back: git push origin {at}:refs/heads/{branch}")
    for p in stacked:
        print(f"branch {branch} is the base of open pull request #{p['number']} \"{p['title']}\": it is retargeted to {target} first; "
              f"to undo, while {branch} exists: gh api -X PATCH repos/{repo}/pulls/{p['number']} -f base={branch}")
        capped = kit.review_rounds([label["name"] for label in p["labels"]]) >= kit.ROUND_CAP
        if not p["draft"] or capped:
            print(f"  pull request #{p['number']} is {'at its review cap' if capped else 'Ready'}: a change of base starts no review run, "
                  f"and its diff against {target} has had no review")
    if stacked:
        print(f"a pull request on {branch} may be another session's: tell its owner that its base is {target}")
    if dry_run:
        print(f"dry run: would retarget {len(stacked)} pull requests to {target} and delete branch {branch}")
        return 0
    for p in stacked:
        try:
            send(f"repos/{repo}/pulls/{p['number']}", {"base": target}, method="PATCH")
        except ANSWER_ERRORS as e:  # no further write in a state nobody has read
            print(f"the change of base of pull request #{p['number']} failed: {type(e).__name__}: {e}")
            break
    try:
        left = stacked_on(repo, branch)
    except ANSWER_ERRORS as e:
        print(f"the read-back of the pull requests on {branch} failed: {type(e).__name__}: {e}")
        print(f"BASES UNKNOWN: look at the pull requests named above before anything else; branch {branch} is not deleted")
        return 4
    for p in left:
        print(f"REFUSED: pull request #{p['number']} still has the base {branch}: the branch {branch} is not deleted. "
              f"Run the command again; where a change of base was refused, the refusal above says why")
    if left:
        return 1
    try:
        send(f"repos/{repo}/git/refs/heads/{quote(branch)}", {}, method="DELETE")
        print(f"deleted branch {branch} (it was at {at})")
        return 0
    except ANSWER_ERRORS as e:  # a deletion whose answer is missing may have landed: the branch is read back
        print(f"deleting branch {branch} failed: {type(e).__name__}: {e}")
    try:
        kit.gh_json(ref)
    except ANSWER_ERRORS as e:
        if isinstance(e, kit.Refused) and GONE.search(str(e)):
            print(f"read back: branch {branch} IS deleted (it was at {at})")
            return 0
        print(f"the read-back of branch {branch} failed: {type(e).__name__}: {e}")
        print(f"BRANCH STATE UNKNOWN: look at branch {branch} before anything else")
        return 4
    print(f"REFUSED: branch {branch} still exists: the pull requests on it have the base {target}")
    return 1


def thread_reasons(threads, changed_since, moved=lambda comment: False, capped=False):
    """What the threads of a pull request hold against a merge: any unresolved thread, and any
    review finding that was resolved without its answer (tools/pr_gates.py); `moved` reads a reply
    that moved a finding to the collection ticket at the cap (pr_gates.leftovers), and `capped`, the
    pull request at the cap, makes the errors name that move."""
    unresolved = sum(not t["isResolved"] for t in threads)
    errors = [f"{unresolved} unresolved threads" + (f": {pr_gates.MOVE}" if capped else "")] if unresolved else []
    return errors + [e for e in pr_gates.findings_errors(threads, changed_since, moved, capped) if not e.startswith("unresolved")]


def blockers(threads, changed_since, settings, squash, unread=(), moved=lambda comment: False, capped=False):
    """Everything besides the checks that holds a merge: the threads; merge rules that are not as
    tools/ruleset.json defines them, or that this token could not read (`unread`: a setting nobody
    read is not a pass); and what the title gate holds against the title and the description, which
    this tool writes into the commit on main. The required checks are read from the file, so a
    server that differs from it means this run would verify another list than the server enforces;
    with the ruleset off for an over-red merge nothing would correct that."""
    return (thread_reasons(threads, changed_since, moved, capped) + [f"merge checks are not as defined: {e}" for e in settings]
            + [f"merge checks were not read in full, run the merge with a login that can read them: {n}" for n in unread]
            + [f"the squash commit would carry it: {e}" for e in squash])


def held_by(repo, pr, threads, changed_since, settings, unread=(), pages=None):
    """(review rounds, blockers) of a pull request as the forge sent it: the rounds and the moves to the
    collection ticket from pr_gates.leftovers, the cap from those rounds, and the title gate over its
    title and description. `pages` is the forge's list call; a self-test passes its own."""
    rounds, moved = pr_gates.leftovers(repo, pr, pages)
    return rounds, blockers(threads, changed_since, settings, pr_gates.title_errors(pr["title"], [], pr["body"]), unread,
                            moved, rounds >= kit.ROUND_CAP)


def arguments(argv):
    """(pull request, sha, waiver or None) of a merge call, or None when the call is not understood.
    An --over-red whose value is missing or is not a waiver is not understood: it never falls back
    to a plain merge. An option this tool does not know is not understood either: a mistyped
    --dry-run must not merge."""
    spec = argv[argv.index("--over-red") + 1] if "--over-red" in argv[:-1] else None
    waiver = parse_waiver(spec) if spec else None
    unknown = [a for a in argv if a.startswith("--") and a not in ("--dry-run", "--over-red")]
    positional = [a for a in argv if not a.startswith("--") and a != spec]
    if unknown or ("--over-red" in argv and not waiver) or len(positional) != 2 or not positional[0].isdigit():
        return None
    return int(positional[0]), positional[1], waiver


def deletion(argv):
    """(pull request, dry run) of a --delete-branch call, or None when the call is not understood: the
    flag first, one number, and nothing else but --dry-run."""
    if argv[:1] != ["--delete-branch"] or len(argv) not in (2, 3) or not argv[1].isdigit() or argv[2:] not in ([], ["--dry-run"]):
        return None
    return int(argv[1]), argv[2:] == ["--dry-run"]


USAGE = ("usage: merge_pr.py <pr> <full head sha> [--dry-run] [--over-red <pr>@<full head sha>=<check>[,<check>]]\n"
         "       merge_pr.py --assert-settings | --apply-settings   (alone: a settings call takes no other argument)\n"
         "       merge_pr.py --delete-branch <merged pr> [--dry-run]")


def run(argv):
    if "--delete-branch" in argv:
        understood = deletion(argv)
        if not understood:
            print(USAGE)
            return 2
        return delete_branch(kit.repo(), *understood)
    if "--assert-settings" in argv or "--apply-settings" in argv:
        if len(argv) != 1:  # `--apply-settings --dry-run` would write
            print(USAGE)
            return 2
        repo = kit.repo()
        if "--apply-settings" in argv:
            existing = [r for r in kit.gh_json(f"repos/{repo}/rulesets") if r["name"] == ruleset()["name"]]
            if existing:
                send(f"repos/{repo}/rulesets/{existing[0]['id']}", ruleset())
            else:
                send(f"repos/{repo}/rulesets", ruleset(), method="POST")
            print("ruleset written")
        info = kit.gh_json(f"repos/{repo}")
        errors, notes = settings_errors(ruleset(), info, kit.gh_json(f"repos/{repo}/rules/branches/{info['default_branch']}"),
                                        kit.gh_json(f"repos/{repo}/rulesets"), lambda rid: kit.gh_json(f"repos/{repo}/rulesets/{rid}"))
        for n in notes:
            print("note:", n)
        for e in errors:
            print("ERROR:", e)
        print(f"merge checks on {repo}: {len(errors)} errors, {len(notes)} NOT CHECKED")
        return settings_exit(errors, notes)

    understood = arguments(argv)
    if not understood:
        print(USAGE)
        return 2
    number, sha, waiver = understood
    repo = kit.repo()
    pr, info = kit.gh_json(f"repos/{repo}/pulls/{number}"), kit.gh_json(f"repos/{repo}")
    head, default_branch = pr["head"]["sha"], info["default_branch"]
    settings, notes = settings_errors(ruleset(), info, kit.gh_json(f"repos/{repo}/rules/branches/{default_branch}"),
                                      kit.gh_json(f"repos/{repo}/rulesets"), lambda rid: kit.gh_json(f"repos/{repo}/rulesets/{rid}"))
    told = {}
    states = head_states(repo, head, required(ruleset()), told)
    threads = pr_gates.fetch_threads(repo, number)
    changed = lambda path, at: pr_gates.blob_at(repo, path, at) != pr_gates.blob_at(repo, path, head)
    behind = kit.gh_json(f"repos/{repo}/compare/{pr['base']['ref']}...{head}")["behind_by"]
    rounds, held = held_by(repo, pr, threads, changed, settings, notes)
    verdict, reasons, waived = decide(number, sha, pr, default_branch, states, held, behind, waiver,
                                      taking_main(rounds, told.get("review"), default_branch))
    print(f"{repo}#{number} at {head[:8]}: " + ", ".join(f"{c}={s}" for c, s in states.items()) + f"; {len(threads)} threads; behind by {behind}"
          f"; {rounds} review rounds (the cap is {kit.ROUND_CAP})")
    for n in notes:
        print("note:", n)
    for r in reasons:
        print("REFUSED:", r)
    if verdict == "refuse":
        return 1
    for name, state in waived:
        print(f"WAIVED with the owner's approval for this item: {name} ({state}) on {head}")
    if "--dry-run" in argv:
        print(f"dry run: would merge ({verdict})")
        return 0
    return merge(repo, number, sha, pr, waived, states, threads)


def self_test():
    fixtures = os.path.join(os.path.dirname(os.path.abspath(__file__)), "fixtures")

    def load(name):
        with open(os.path.join(fixtures, name), encoding="utf-8") as f:
            return json.load(f)

    pr, runs, live = load("pull-request.json"), load("check-runs.json")["check_runs"], load("branch-rules.json")
    combined, statuses = load("status.json"), load("statuses.json")  # one real status from the two endpoints; another head than check-runs.json, on purpose
    info, listed, full = load("repository.json"), load("rulesets.json"), load("ruleset-detail.json")
    sha, number, cases = pr["head"]["sha"], pr["number"], []

    def case(name, passed, detail=""):
        cases.append((name, bool(passed), detail))

    def attempt(fn, *args):
        """The result, or the exception as a value: a broken tool then fails its case instead of ending the suite."""
        try:
            return fn(*args)
        except Exception as e:
            return e

    # states, from what the forge really answered for one head
    run0 = next(r for r in runs if r["name"] == "gates")
    pin = run0["app"]["id"]  # the app that really reported the check: the id the ruleset pins
    G, R = {"gates": pin}, {"review": pin}
    real_states = context_states({**G, **R}, runs, statuses)
    case("states: the real check run of the gates job is read", real_states["gates"] in ("success", "failed"), real_states)
    case("states: the real review status is read from the list of statuses, which names its creator",
         len(statuses) >= 1 and real_states["review"] == "success", (len(statuses), real_states))
    trap = combined["statuses"]
    case("states: the combined status drops the creator, so the same status read from it does not count for the pinned context",
         len(trap) >= 1 and all(s["id"] in {x["id"] for x in statuses} for s in trap) and all("creator" not in s for s in trap)
         and context_states(R, [], trap)["review"] == "absent", trap)
    asked = []

    def forge_of_head(path):
        asked.append(path)
        return (load("check-runs.json") if "/check-runs?" in path else load("statuses.json") if "/statuses?" in path
                else load("status.json") if "/status?" in path or path.endswith("/status") else {})  # the old read, paged or not

    saved, kit.gh_json = kit.gh_json, forge_of_head
    try:
        read = attempt(head_states, "o/r", sha, {**G, **R})
    finally:
        kit.gh_json = saved
    case("read: the tool asks the forge for the list of statuses, and reads the review from it",
         isinstance(read, dict) and read["review"] == "success" and any("/statuses?" in p for p in asked), (read, asked))
    # the cases below edit the captured statuses (a test may edit a loaded payload). The stand-ins for an
    # empty capture keep the suite running to its report; the two cases above, which need a status in
    # each capture, are the floor that fails it then
    from_list = statuses[0] if statuses else {"context": "review"}  # from the list: it names its creator
    from_combined = trap[0] if trap else {"context": "review"}  # from the combined status: no creator
    two = [dict(from_list, state="error", id=1), dict(from_list, state="success", id=2)]
    case("states: the newest status of a context counts, whatever the order of the list",
         (context_states(R, [], two)["review"], context_states(R, [], two[::-1])["review"]) == ("success", "success"))
    case("states: an older success does not outvote a newer error", context_states(R, [], [dict(two[0], id=3), two[1]])["review"] == "failed")
    mixed = two + [dict(from_list, state="error", id=3, creator=dict(from_list.get("creator") or {}, login="someone"))]  # the poster's two, then a stranger's, newer
    case("states: a newer status from another creator is ignored, the pinned poster's newest counts, whatever the order",
         (context_states(R, [], mixed)["review"], context_states(R, [], mixed[::-1])["review"],
          context_states(R, [], [dict(two[0], id=4), two[1], dict(mixed[2], state="success")])["review"]) == ("success", "success", "failed"),
         mixed)
    newer = dict(run0, id=run0["id"] + 1)
    for name, change, want in [("a completed success", {"status": "completed", "conclusion": "success"}, "success"),
                               ("a failure", {"status": "completed", "conclusion": "failure"}, "failed"),
                               ("a cancelled run", {"status": "completed", "conclusion": "cancelled"}, "failed"),
                               ("a skipped job is not a success", {"status": "completed", "conclusion": "skipped"}, "skipped"),
                               ("a queued run", {"status": "queued", "conclusion": None}, "running"),
                               ("a run in progress", {"status": "in_progress", "conclusion": None}, "running")]:
        got = context_states(G, [dict(run0, **change)], [])["gates"]
        case(f"states: {name}", got == want, got)
    got = context_states(G, [dict(run0, status="completed", conclusion="success"), dict(newer, status="completed", conclusion="failure")], [])
    case("states: the newest run of a name counts", got["gates"] == "failed", got)
    rerun = context_states(G, [dict(newer, status="completed", conclusion="success"), dict(run0, status="completed", conclusion="failure")], [])
    case("states: a green re-run after a failure is green, whatever the order of the list", rerun["gates"] == "success", rerun)

    def ran(name, number, began, ended, conclusion="success", suite=1):
        """A check run of `name`: its id, the times it began and ended, None at work, and its check suite."""
        return dict(run0, name=name, id=number, status="completed" if ended else "in_progress", conclusion=conclusion if ended else None, check_suite={"id": suite},
                    started_at=f"2026-12-31T{began}Z", completed_at=f"2026-12-31T{ended}Z" if ended else None)

    green = ran("gates", 5, "10:30:00", "10:30:50")
    # the second attempt of run 52956603184, which ran the failed `gates` alone: its ids and times as the forge lists them (issue K1366)
    again = [ran("gates", 163974299028, "12:04:02", "12:04:50"), ran("suite (fenced)", 163974299549, "11:35:37", "11:55:32"), ran("self-tests", 163974299806, "11:29:54", "11:43:56"),
             ran("suite (rest)", 163974300593, "11:29:54", "11:57:36"), ran("suite (stages)", 163974355383, "11:37:43", "12:02:23")]
    read = {name: context_states(G, listed_runs, [])["gates"] for name, listed_runs in {
        "a part that ended after it began": [green, ran("suite (rest)", 6, "10:20:00", "10:40:00")], "a replay that did": [ran("self-tests", 6, "10:20:00", "10:40:00"), green],
        "a part at work": [green, ran("suite (rest)", 6, "10:20:00", None)], "parts alone": [ran("suite (rest)", 6, "10:20:00", "10:40:00")],
        "an older run that ended last": [dict(green, id=9), ran("suite (rest)", 6, "10:10:00", "10:20:00", suite=2)],
        "the newer run, ended": [ran("gates", 7, "10:30:00", "10:30:50", "failure", 2), ran("suite (rest)", 6, "10:10:00", "10:20:00", suite=2), dict(green, id=9)],
        "a part that ended before": [green, ran("suite (rest)", 4, "10:10:00", "10:30:00")], "the failed job run again": again,
        "another job": [green, ran("windows (rest)", 6, "10:20:00", "10:40:00")]}.items()}
    case("states: a gates that began before a job it reads ended is running, whatever it ended with, and so is one that has not begun beside such a job; one that began after each ended counts, whatever the ids say, and another job changes nothing",
         read == {"a part that ended after it began": "running", "a replay that did": "running", "a part at work": "running", "parts alone": "running", "an older run that ended last": "running",
                  "the newer run, ended": "failed", "a part that ended before": "success", "the failed job run again": "success", "another job": "success"}, read)
    case("states: a check nobody reported is absent", context_states(R, runs, [])["review"] == "absent")
    one = lambda state, login="github-actions[bot]": [dict(from_list, state=state, id=1, creator=dict(from_list.get("creator") or {}, login=login))]
    case("states: a success status", context_states(R, [], one("success"))["review"] == "success")
    case("states: a status of the pinned context from another creator than the Actions bot does not count",
         (context_states(R, [], one("success", "someone"))["review"], context_states(R, [], [dict(from_combined, state="success", id=1)])["review"])
         == ("absent", "absent"))
    case("states: a context nobody pinned takes a status from any creator", context_states({"review": None}, [], one("success", "someone"))["review"] == "success")
    case("states: a context pinned to an app whose poster this tool does not know takes no status, with or without a creator",
         (context_states({"review": 999}, [], one("success"))["review"], context_states({"review": 999}, [], [dict(from_combined, state="success", id=1)])["review"])
         == ("absent", "absent"))
    case("states: a pending status is running", context_states(R, [], one("pending"))["review"] == "running")
    case("states: an error status is a failure", context_states(R, [], one("error"))["review"] == "failed")
    both = context_states(G, [dict(run0, status="completed", conclusion="success")],
                          [{"context": "gates", "state": "failure", "creator": {"login": "github-actions[bot]"}, "id": 1}])
    case("states: a check and a status of one name must both pass", both["gates"] == "failed", both)
    passed = dict(run0, status="completed", conclusion="success")
    stranger = dict(passed, app={**run0["app"], "id": pin + 1})
    case("states: a check run from another app than the pinned one does not count",
         (context_states(G, [stranger], [])["gates"], context_states(G, [passed], [])["gates"]) == ("absent", "success"))
    case("states: a context nobody pinned takes a check run from any app", context_states({"gates": None}, [stranger], [])["gates"] == "success")

    # the decision
    ready = json.loads(json.dumps(pr))
    ready.update(state="open", draft=False, auto_merge=None)
    ready["base"]["ref"] = "main"
    green = {"gates": "success", "review": "success"}

    def verdict(states=green, threads=(), behind=0, waiver=None, given=sha, costs=None, **change):
        return decide(number, given, {**ready, **change}, "main", states, list(threads), behind, parse_waiver(waiver) if waiver else None, costs)

    case("decide: all green merges", verdict()[0] == "merge", verdict())
    case("decide: a short sha is refused, and told why", verdict(given=sha[:12])[1] == ["need the full 40-character head sha"], verdict(given=sha[:12]))
    case("decide: a moved head is refused", verdict(given="0" * 40)[0] == "refuse")
    case("decide: a Draft is refused", verdict(draft=True)[0] == "refuse")
    case("decide: a closed pull request is refused", verdict(state="closed")[0] == "refuse")
    case("decide: armed auto-merge is refused", verdict(auto_merge={"merge_method": "squash"})[0] == "refuse")
    case("decide: a branch behind its base is refused", verdict(behind=2)[0] == "refuse")

    # what taking main costs at the review cap, from the review status of the head: the real one of the round of pull
    # request 181, which did not converge on one file, the real one of pull request K22, which converged, and the real
    # error of the run that ended as `cap` on 181's merge of main, 3523ce1; the states the forge sent on none of them,
    # pending and a success in neither form, are the converged one edited
    unconverged, converged, capped_head = load("statuses-not-converged.json"), load("statuses.json"), load("statuses-cap-error.json")
    told, told_too, told_error = {}, {}, {}
    context_states(R, [], unconverged, told)
    context_states(R, [], converged, told_too)
    # the list of 3523ce1 carries the paid round's success above the error, so the error is taken out of it alone
    context_states(R, [], [s for s in capped_head if s.get("context") == "review" and s.get("state") == "error"], told_error)
    old = verdict(behind=2)[1]
    case("taking main: below the cap a branch behind its base is told to update it, as before",
         taking_main(kit.ROUND_CAP - 1, told.get("review"), "main") is None and old == ["the branch is 2 commits behind main: update it and let the checks run"], old)
    # the owner's choice as its words, not the tool's constant: a change of the words of OWNERS_CHOICE turns the cases
    # that read it red.
    choice = ("makes the review of the new head end as `cap` before any pass, and the merge needs the owner's choice: "
              "a paid round, over red at the new head, or hold")
    got = taking_main(kit.ROUND_CAP, told.get("review"), "main")
    refused = verdict(behind=2, costs=got)[1]
    case("taking main: the real status of a round that did not converge on one file says that taking main makes the review of the new head end as cap before any pass and needs the owner's choice",
         len(unconverged) >= 1 and "did not converge on 1 files" in (got or "") and (got or "").endswith(f"taking main {choice}")
         and refused == [f"the branch is 2 commits behind main: {got}"], (got, refused))
    got = taking_main(kit.ROUND_CAP, told_too.get("review"), "main")
    replays, otherwise = "replays from the cache, as no round, where main changed none", f"; otherwise taking main {choice} ("
    case("taking main: the real status of a round that converged names the conditions of a replay and the entry, and the owner's choice where they do not hold",
         len(converged) >= 1 and "converged on every file" in (got or "") and "a-review-the-cache-answers-is-no-round.md" in (got or "")
         and replays in (got or "") and otherwise in (got or "") and (got or "").index(replays) < (got or "").index(otherwise)
         and "free" not in (got or ""), got)
    done = (told_too.get("review") or {"context": "review", "state": "success", "description": "review completed: x"})
    # the captured error of a run that ended as `cap`, and every state but `success` with a description in the converged
    # form, so that a check of the state narrowed to one of them is seen red
    unknown = {"no status": None, "error": told_error.get("review"), "pending": dict(done, state="pending"),
               "error, converged words": dict(done, state="error"), "failure, converged words": dict(done, state="failure"),
               "success": dict(done, description="review did not complete: cap: 1 review rounds reached, the cap is 1")}
    got = {name: taking_main(kit.ROUND_CAP, post, "main") for name, post in unknown.items()}
    case("taking main: a head not known to have converged is told what a round that did not converge is told, with the state read",
         unknown["error"] is not None and "review did not complete: cap: " in (got["error"] or "")
         and all("is not known" in (text or "") and (text or "").endswith(f"taking main {choice}")
                 and ("no review status" if unknown[name] is None else f"review is {unknown[name]['state']}") in text
                 for name, text in got.items()), got)
    writer = "f\"review completed{f', NOT converged on {len(capped)} files' if capped else ''}: {summary}\""
    rendered = [f"review completed{f', NOT converged on {len(capped)} files' if capped else ''}: s" for capped in ([], ["a", "b"])]
    case("taking main: the reviewer writes the description this tool reads, in both forms",
         writer in kit.read(os.path.join(os.path.dirname(os.path.abspath(__file__)), "review", "review.py"))
         and [m and m.group(1) for m in map(ROUND_TOLD.match, rendered)] == [None, "2"] and ROUND_TOLD.match(rendered[0]), rendered)

    # the refusal as the tool prints it, against a forge that answers from the captures: a pull request at the cap whose
    # round did not converge on one file, its branch two commits behind main
    capped = dict(ready, labels=[{"name": f"{kit.ROUND_LABEL}{kit.ROUND_CAP}"}])
    answers = [("graphql", {"data": {"repository": {"pullRequest": {"reviewThreads": {"nodes": [], "pageInfo": {"hasNextPage": False}}}}}}),
               ("--paginate", [[]]), ("/compare/", {"behind_by": 2}), ("/check-runs?", load("check-runs.json")), ("/statuses?", unconverged),
               (f"/pulls/{number}", capped), ("/rules/branches/", live), ("/rulesets/", full), ("/rulesets", listed)]
    saved, out = (kit.repo, kit.gh_json), io.StringIO()
    kit.repo, kit.gh_json = (lambda: "o/r"), (lambda *args: next((a for k, a in answers if k in args[0]), info))
    try:
        with contextlib.redirect_stdout(out):
            code = attempt(run, [str(number), sha, "--dry-run"])
    finally:
        kit.repo, kit.gh_json = saved
    case("run: at the cap a branch behind main is refused with what taking main costs, read from the review status of its head",
         code == 1 and "REFUSED: the branch is 2 commits behind main: the round at the cap did not converge on 1 files" in out.getvalue(),
         (code, out.getvalue()))
    case("decide: another base branch is refused", decide(number, sha, ready, "trunk", green, [], 0, None)[0] == "refuse")
    case("decide: an unresolved thread is refused", verdict(threads=["1 unresolved threads"])[0] == "refuse")
    case("decide: no required checks is refused", verdict(states={})[0] == "refuse")
    for state in ("failed", "skipped", "absent", "running"):
        case(f"decide: a check that is {state} is refused", verdict(states={**green, "review": state})[0] == "refuse")
    red = {"gates": "success", "review": "absent"}
    w = f"{number}@{sha}=review"
    v = verdict(states=red, waiver=w)
    case("waiver: a named absent check merges over red", v[0] == "over-red" and v[2] == [("review", "absent")], v)
    case("waiver: a failed and a skipped check, both named", verdict(states={"gates": "failed", "review": "skipped"},
                                                                    waiver=f"{number}@{sha}=gates,review")[0] == "over-red")
    case("waiver: a check nobody named still blocks", verdict(states={"gates": "failed", "review": "skipped"}, waiver=w)[0] == "refuse")
    case("waiver: a running check is never waived", verdict(states={**green, "review": "running"}, waiver=w)[0] == "refuse")
    case("waiver: an unresolved thread is never waived", verdict(states=red, threads=["1 unresolved threads"], waiver=w)[0] == "refuse")
    case("waiver: another pull request is refused", verdict(states=red, waiver=f"{number + 1}@{sha}=review")[0] == "refuse")
    moved = verdict(states=red, waiver=f"{number}@{'0' * 40}=review")
    case("waiver: another head voids it", moved[0] == "refuse" and "void" in moved[1][0], moved)
    typo = verdict(states=red, waiver=f"{number}@{sha}=reveiw")
    case("waiver: a mistyped name waives nothing and stops", typo[0] == "refuse" and any("waives nothing" in r for r in typo[1]), typo)
    passing = verdict(states=red, waiver=f"{number}@{sha}=review,gates")
    case("waiver: naming a passing check stops the run", passing[0] == "refuse" and passing[2] == [], passing)
    case("waiver: the record holds only what was waived", verdict(states=red, waiver=w)[2] == [("review", "absent")])
    case("waiver: a spec without a full sha is not a waiver", parse_waiver(f"{number}@{sha[:10]}=review") is None)
    case("waiver: a spec without checks is not a waiver", parse_waiver(f"{number}@{sha}=") is None)

    # the server-side settings, against the real answer of the rules endpoint
    expected = ruleset()
    case("settings: the live rules match the definition", not compare_rules(expected, live), compare_rules(expected, live))
    case("settings: required checks are named, each with the app pinned to report it",
         list(required(expected)) == ["gates", "review"] and set(required(expected).values()) == {pin}, required(expected))
    without = [r for r in live if r["type"] != "required_status_checks"]
    case("settings: a missing rule is an error", any("required_status_checks is not active" in e for e in compare_rules(expected, without)))
    loose = json.loads(json.dumps(live))
    next(r for r in loose if r["type"] == "pull_request")["parameters"]["required_review_thread_resolution"] = False
    case("settings: thread resolution switched off is an error", any("required_review_thread_resolution" in e for e in compare_rules(expected, loose)))
    fewer = json.loads(json.dumps(live))
    next(r for r in fewer if r["type"] == "required_status_checks")["parameters"]["required_status_checks"].pop()
    case("settings: a required check removed is an error", any("required_status_checks is" in e for e in compare_rules(expected, fewer)))
    anyone = json.loads(json.dumps(live))
    for c in next(r for r in anyone if r["type"] == "required_status_checks")["parameters"]["required_status_checks"]:
        c["integration_id"] = None
    case("settings: a check anyone may report is an error", any("required_status_checks is" in e for e in compare_rules(expected, anyone)))
    case("settings: no active rules at all is an error", len(compare_rules(expected, [])) == len(expected["rules"]))
    grown = json.loads(json.dumps(live))
    next(r for r in grown if r["type"] == "pull_request")["parameters"]["a_parameter_the_forge_added"] = True
    case("settings: a parameter the forge added and nobody pinned is an error",
         any("a_parameter_the_forge_added" in e and "does not name" in e for e in compare_rules(expected, grown)), compare_rules(expected, grown))
    more = live + [{"type": "required_signatures", "ruleset_id": live[0]["ruleset_id"]}]
    case("settings: a rule the server carries and the file does not name is an error",
         any("a rule required_signatures" in e for e in compare_rules(expected, more)) and not compare_rules(expected, live), compare_rules(expected, more))

    def settings(repo=info, rulesets=listed, **change):
        return settings_errors(expected, repo, live, rulesets, lambda rid: {**full, **change})

    case("settings: the real repository and ruleset are clean, with nothing unchecked", settings() == ([], []), settings())
    case("settings: auto-merge allowed is an error", any("auto-merge is allowed" in e for e in settings(repo={**info, "allow_auto_merge": True})[0]))
    hidden = {k: v for k, v in info.items() if k != "allow_auto_merge"}
    got = attempt(lambda: settings(repo=hidden))
    case("settings: an auto-merge setting the token cannot read is NOT CHECKED",
         isinstance(got, tuple) and got[0] == [] and len(got[1]) == 1 and "auto-merge setting NOT CHECKED" in got[1][0], got)
    case("settings: a disabled ruleset is an error", any("is disabled, not active" in e for e in settings(enforcement="disabled")[0]))
    case("settings: a ruleset in evaluate mode is an error", any("is evaluate, not active" in e for e in settings(enforcement="evaluate")[0]))
    actor = [{"actor_id": 5, "actor_type": "RepositoryRole", "bypass_mode": "always"}]
    case("settings: a bypass actor is an error", any("bypass actors" in e for e in settings(bypass_actors=actor)[0]))
    blind = settings_errors(expected, info, live, listed, lambda rid: {k: v for k, v in full.items() if k != "bypass_actors"})
    case("settings: a bypass list the token cannot read is NOT CHECKED", blind[0] == [] and any("bypass list NOT CHECKED" in n for n in blind[1]), blind)
    got = attempt(lambda: settings(rulesets=[]))
    case("settings: no ruleset of that name is an error", isinstance(got, tuple) and any("0 rulesets are named" in e for e in got[0]), got)
    case("settings: two rulesets of that name is an error", any("2 rulesets are named" in e for e in settings(rulesets=listed + listed)[0]))
    elsewhere = [dict(r, ruleset_id=r["ruleset_id"] + 1) if r["type"] == "required_status_checks" else r for r in live]
    got = settings_errors(expected, info, elsewhere, listed, lambda rid: full)[0]
    case("settings: a rule that only another ruleset supplies is missing from this one",
         any("required_status_checks is not active" in e for e in got), got)
    case("settings: a rule another ruleset puts on the branch is an error", any("other rulesets put rules" in e for e in got), got)
    nothing = lambda p, s: False
    case("blockers: merge rules that differ from the definition hold the merge",
         blockers([], nothing, ["rule deletion is not active on the default branch"], []) ==
         ["merge checks are not as defined: rule deletion is not active on the default branch"] and blockers([], nothing, [], []) == [])
    case("blockers: a setting that could not be read holds the merge",
         blockers([], nothing, [], [], ["bypass list NOT CHECKED"]) ==
         ["merge checks were not read in full, run the merge with a login that can read them: bypass list NOT CHECKED"])
    case("blockers: what the title gate holds against title and description holds the merge",
         blockers([], nothing, [], ["the description: machine-bound string (drive-path)"]) ==
         ["the squash commit would carry it: the description: machine-bound string (drive-path)"])
    case("settings: nothing wrong and nothing unread is exit 0", settings_exit([], []) == 0)
    case("settings: a setting NOT CHECKED is its own exit code, not the 0 of a pass", settings_exit([], ["a note"]) == kit.PARTLY != 0)
    case("settings: an error is red, whatever else could not be read", settings_exit(["an error"], ["a note"]) == 1)
    asked = []

    def no_forge():
        asked.append("repo")
        raise kit.Refused("the forge was asked")

    saved, kit.repo = kit.repo, no_forge
    try:
        with contextlib.redirect_stdout(io.StringIO()):
            got = attempt(run, ["--apply-settings", "--dry-run"]), attempt(run, ["--assert-settings", "8"])
            unasked = list(asked)
            control = attempt(run, ["--assert-settings"])  # alone, the call reaches for the forge: the probe sees it
    finally:
        kit.repo = saved
    case("call: a settings call with another argument is usage, and asks the forge nothing", got == (2, 2) and not unasked, (got, unasked))
    case("call: a settings call alone asks the forge, so the probe above can see a call",
         asked == ["repo"] and isinstance(control, kit.Refused), (asked, control))

    # the call
    spec = f"{number}@{sha}=review"
    case("call: a pull request and a head", attempt(arguments, [str(number), sha]) == (number, sha, None))
    case("call: a dry run is the same call", attempt(arguments, [str(number), sha, "--dry-run"]) == (number, sha, None))
    case("call: a waiver is parsed", attempt(arguments, [str(number), sha, "--over-red", spec]) == (number, sha, (number, sha, ["review"])))
    case("call: a bare check name is not a waiver, and not a plain merge either", attempt(arguments, [str(number), sha, "--over-red", "review"]) is None)
    case("call: --over-red without a value is not understood", attempt(arguments, [str(number), sha, "--over-red"]) is None)
    case("call: a head alone is not understood", attempt(arguments, [sha]) is None)
    case("call: a pull request alone is not understood", attempt(arguments, [str(number)]) is None)
    case("call: a pull request that is no number is not understood", attempt(arguments, ["x", sha]) is None)
    case("call: a mistyped option is not understood, so it cannot merge", attempt(arguments, [str(number), sha, "--dryrun"]) is None)
    case("call: --over-red glued to its value is not understood", attempt(arguments, [str(number), sha, f"--over-red={spec}"]) is None)

    # the threads, from what the forge really answered for a reviewed pull request
    threads = pr_gates.fixture_threads()
    found = pr_gates.finding_threads(threads)
    case("threads: the real answer holds a finding thread", len(found) >= 1, f"{len(found)} of {len(threads)}")
    if found:
        def thread(resolved, body=None):
            t = json.loads(json.dumps(found[0][0]))
            t["isResolved"] = resolved
            t["comments"]["nodes"] = t["comments"]["nodes"][:1]
            if body is not None:
                t["comments"]["nodes"][0]["body"] = body
            return t

        same, differs = (lambda p, s: False), (lambda p, s: True)
        case("threads: none is nothing against the merge", thread_reasons([], same) == [])
        case("threads: a resolved and answered finding is nothing against it", thread_reasons([thread(True)], differs) == [])
        got = thread_reasons([thread(False), thread(False)], differs)
        case("threads: unresolved threads are counted, once", got == ["2 unresolved threads"], got)
        got = thread_reasons([thread(False, body="a question from a person")], differs)
        case("threads: an unresolved thread without a finding blocks too", got == ["1 unresolved threads"], got)
        got = thread_reasons([thread(True)], same)
        case("threads: a finding resolved without its answer blocks", len(got) == 1 and "without changing the file" in got[0], got)
        moved = json.loads(json.dumps(thread(True)))
        # edited: the finding on the design record, where a reply alone answers nothing, and a reply of the owner
        # that moves it to the collection ticket #39, as a session writes one at the cap; the reply is written for
        # the case, and the real moves of pull request K38 were read through these functions, read-only, on 2026-10-21
        on_record = json.dumps([dict(f, file="kurz-design.md") for f in found[0][1]])
        moved["comments"]["nodes"][0]["body"] = pr_gates.MARK.sub(lambda m: f"<!-- kurz-review:findings {on_record} -->",
                                                                  moved["comments"]["nodes"][0]["body"])
        moved["comments"]["nodes"].append(dict(moved["comments"]["nodes"][0], body="Moved to the collection ticket #39.",
                                               author={"login": "the-owner"}, authorAssociation="OWNER"))
        at_cap, below_cap = pr_gates.moved_to("o/r", [39]), pr_gates.moved_to("o/r", [])
        got = (thread_reasons([moved], same, at_cap), thread_reasons([moved], same, below_cap))
        case("threads: at the cap a finding moved to the collection ticket is nothing against the merge, and with no ticket it blocks",
             got[0] == [] and len(got[1]) == 1 and "without changing the file" in got[1][0], got)
        got = (blockers([moved], same, [], [], (), at_cap), blockers([moved], same, [], []))
        case("blockers: the threads are read with the moves to the collection ticket the caller passes",
             got[0] == [] and len(got[1]) == 1, got)
        got = (thread_reasons([thread(True), thread(False)], same, at_cap, True), thread_reasons([thread(True), thread(False)], same, at_cap))
        case("threads: at the cap an unresolved thread and a finding not moved name the move to the collection ticket, below it the edit",
             len(got[0]) == 2 and all(e.endswith(pr_gates.MOVE) for e in got[0])
             and len(got[1]) == 2 and got[1][0] == "1 unresolved threads" and "without changing the file" in got[1][1]
             and not any(pr_gates.MOVE in e for e in got[1]), got)
        got = (blockers([thread(False)], same, [], [], (), at_cap, True), blockers([thread(False)], same, [], []))
        case("blockers: the threads are read at the cap the caller passes, and below it by default",
             len(got[0]) == 1 and got[0][0].endswith(pr_gates.MOVE) and got[1] == ["1 unresolved threads"], got)
        # the forge's real answer for the open issues of the collection label, whose one issue is #39
        ticket_pages = lambda path: pr_gates.fixture_issues() if f"labels={kit.LEFTOVERS_LABEL}" in path else []
        labelled = lambda n: {"title": "ok", "body": "", "labels": [{"name": f"{kit.ROUND_LABEL}{n}"}]}
        got = {n: held_by("o/r", labelled(n), [moved], same, [], (), ticket_pages) for n in (kit.ROUND_CAP - 1, kit.ROUND_CAP, kit.ROUND_CAP + 1)}
        case("held: below the cap a finding moved to the collection ticket blocks and names the edit, at the cap and over it nothing holds",
             got[kit.ROUND_CAP - 1][0] == kit.ROUND_CAP - 1 and len(got[kit.ROUND_CAP - 1][1]) == 1
             and "without changing the file" in got[kit.ROUND_CAP - 1][1][0]
             and pr_gates.MOVE not in got[kit.ROUND_CAP - 1][1][0] and got[kit.ROUND_CAP] == (kit.ROUND_CAP, [])
             and got[kit.ROUND_CAP + 1] == (kit.ROUND_CAP + 1, []), got)
        got = held_by("o/r", labelled(kit.ROUND_CAP), [thread(False)], same, [], (), ticket_pages)
        case("held: at the cap a thread not moved names the move", len(got[1]) == 1 and got[1][0].endswith(pr_gates.MOVE), got)

    # one write, against a gh that answers what it is told to
    def sent(answer):
        def run(cmd, **how):
            if isinstance(answer, Exception):
                raise answer
            return answer
        saved, kit.run = kit.run, run
        try:
            return attempt(send, "repos/o/r/pulls/1/merge", {})
        finally:
            kit.run = saved

    case("send: an answer is read as the object it is, and no answer as an empty one", (sent('{"merged": true}'), sent("")) == ({"merged": True}, {}))
    got = sent(kit.Refused("`gh api -X PUT repos/o/r/pulls/1/merge` exited 1: gh: Service Unavailable (HTTP 503)"))
    case("send: a 5xx is unanswered, not refused: the merge may have landed, and is read back", type(got) is kit.Unanswered, repr(got))
    got = sent("<html>502</html>")
    case("send: an answer that is not JSON is unanswered, because the write landed", type(got) is kit.Unanswered, repr(got))
    got = sent("[]")
    case("send: an answer that is not an object is unanswered too", type(got) is kit.Unanswered, repr(got))

    # the gate-flip, against a forge that records every write and fails where it is told to
    class Flip:
        def __init__(self, fail=(), merged=False, restore_fails=0, how="gh: not mergeable (HTTP 405)", silent=False, lands=(), error=None,
                     merged_head=None, checks=None, threads=()):
            self.fail, self.merged, self.restore_fails, self.how, self.silent = set(fail), merged, restore_fails, how, silent
            self.lands, self.error = set(lands), error  # writes that are applied although they fail; what a failure raises
            self.merged_head = merged_head or sha  # the head the pull request is merged at, when it is
            # what the second reading finds: the checks the decision read with these changes, and these threads
            self.checks, self.threads = dict(checks or {}), list(threads)
            self.calls, self.reads, self.enforcement, self.payload, self.records = [], [], "active", None, []
            self.asked = []  # what the second reading asked the forge for

        def head_states(self, repo, head, contexts):
            self.calls.append("checks")  # the second reading is logged with the writes, for its place between them
            self.asked.append(("checks", head, dict(contexts)))
            if "checks" in self.fail:
                raise self.error or kit.Refused("the forge refused the checks")
            return {**red, **self.checks}

        def fetch_threads(self, repo, number):
            self.calls.append("threads")
            self.asked.append(("threads", number))
            if "threads" in self.fail:
                raise self.error or kit.Refused("the forge refused the threads")
            return list(self.threads)

        def send(self, path, payload, method="PUT"):
            what = ({"disabled": "off", "active": "on"}[payload["enforcement"]] if "/rulesets/" in path
                    else "merge" if path.endswith("/merge") else "record")
            self.calls.append(what)
            if what == "on" and self.restore_fails > 0:
                self.restore_fails -= 1
                if "on" in self.lands:
                    self.enforcement = "active"
                raise kit.Refused("refused")
            if what in self.fail:
                if what in self.lands and what in ("off", "on"):
                    self.enforcement = payload["enforcement"]
                if what in self.lands and what == "record":
                    self.records.append(payload["body"])
                raise self.error or kit.Refused(self.how)
            if what == "record":
                self.records.append(payload["body"])
            if what in ("off", "on"):
                self.enforcement = payload["enforcement"]
            if what == "merge":
                self.merged, self.payload = not self.silent, payload
                return {} if self.silent else {"merged": True, "sha": "f" * 40}
            return {}

        def gh_json(self, path):
            kind = "gate-readback" if "/rulesets/" in path else "pr-readback"
            self.reads.append(kind)
            if kind in self.fail:
                raise self.error or kit.Refused(f"the forge refused the {kind}")
            return {"enforcement": self.enforcement} if kind == "gate-readback" else {"merged": self.merged, "head": {"sha": self.merged_head}}

        def gh_pages(self, path):
            self.reads.append("record-readback")
            if "record-readback" in self.fail:
                raise self.error or kit.Refused("refused")
            return [{"body": body} for body in self.records]

    def flip(waived, decided=(), **how):
        fake, g = Flip(**how), globals()
        saved = g["send"], g["find_ruleset"], g["head_states"], pr_gates.fetch_threads, kit.gh_json, kit.gh_pages, time.sleep
        (g["send"], g["find_ruleset"], g["head_states"], pr_gates.fetch_threads, kit.gh_json, kit.gh_pages,
         time.sleep) = (fake.send, (lambda repo: 7), fake.head_states, fake.fetch_threads, fake.gh_json, fake.gh_pages, (lambda seconds: None))
        try:
            with contextlib.redirect_stdout(io.StringIO()) as printed:
                # the decision read `red` and the threads `decided`; an exception that escapes is the case's result
                code = attempt(merge, "o/r", number, sha, ready, waived, dict(red), list(decided))
        finally:
            (g["send"], g["find_ruleset"], g["head_states"], pr_gates.fetch_threads, kit.gh_json, kit.gh_pages, time.sleep) = saved
        fake.out = printed.getvalue()
        return code, fake

    over = [("review", "absent")]
    code, f = flip([])
    case("flip: without a waiver the ruleset is never touched", (code, f.calls) == (0, ["merge"]), (code, f.calls))
    case("flip: the merge names the exact head and squashes", bool(f.payload) and f.payload.get("sha") == sha and f.payload.get("merge_method") == "squash", f.payload)
    case("flip: the squash commit carries the pull request's title and description, which the title gate read",
         bool(f.payload) and f.payload.get("commit_title") == f"{ready['title']} (#{number})" and f.payload.get("commit_message") == (ready["body"] or ""),
         f.payload)
    code, f = flip(over)
    case("flip: with a waiver the ruleset is off for the one merge, restored, and the waiver is recorded",
         (code, f.calls, f.enforcement) == (0, ["off", "checks", "threads", "merge", "on", "record"], "active") and "merged o/r" in f.out,
         (code, f.calls, f.enforcement, f.out))
    case("flip: with a waiver the checks and the threads are read again once the ruleset is off, before the merge",
         f.calls[:4] == ["off", "checks", "threads", "merge"], f.calls)
    code, f = flip(over, checks={"review": "running"})
    case("flip: a check that changed once the ruleset is off merges nothing, and the gate is restored",
         (code, "merge" in f.calls, f.enforcement) == (1, False, "active") and "what the decision read has changed: the checks are now" in f.out,
         (code, f.calls, f.out))
    code, f = flip(over, threads=[{"id": "t9", "isResolved": False}])
    case("flip: a thread that appeared once the ruleset is off merges nothing, and the gate is restored",
         (code, "merge" in f.calls, f.enforcement) == (1, False, "active") and "the threads changed" in f.out, (code, f.calls, f.out))
    captured = pr_gates.fixture_threads()  # the shape pr_gates.fetch_threads returns, as the forge really sent it
    settled = [dict(captured[0], isResolved=True)] if captured else []  # edited: resolved, as a merge needs every thread
    code, f = flip(over, threads=settled, decided=settled)
    case("flip: a resolved thread that both readings hold, in the forge's own shape, is no change, and the merge goes through",
         bool(captured) and (code, "merge" in f.calls) == (0, True), (bool(captured), code, f.calls, f.out[-300:]))
    code, f = flip(over, threads=settled, decided=[dict(settled[0], isResolved=False)] if settled else [])
    case("flip: a thread that changed state without a change of count is named by its id",
         bool(captured) and code == 1 and "1 added, gone or changed: " + captured[0]["id"] in f.out, (code, f.out[-300:]))
    both = [dict(t, isResolved=True) for t in captured]  # edited: resolved, as a merge needs every thread
    code, f = flip(over, threads=list(reversed(both)), decided=both)
    case("flip: the same threads in another order are no change, and the merge goes through",
         len(both) == 2 and (code, "merge" in f.calls) == (0, True), (len(both), code, f.calls, f.out[-300:]))
    code, f = flip(over, threads=[{"isResolved": True}], decided=[{"isResolved": True}])
    case("flip: a thread without an id refuses the second reading, with the gate restored: the readings cannot be compared",
         (code, "merge" in f.calls, f.enforcement) == (1, False, "active") and "cannot be compared" in f.out, (code, f.calls, f.out[-300:]))
    code, f = flip(over, fail={"threads"})
    case("flip: a second reading whose threads read fails merges nothing, and the gate is restored",
         (code, "merge" in f.calls, f.enforcement) == (1, False, "active") and "the second reading of the checks and the threads failed" in f.out,
         (code, f.calls, f.out))
    code, f = flip(over)
    # the contexts of tools/ruleset.json, written out: a wrong set, or a changed file, turns this red
    case("flip: the second reading asks for the decision's head with the required contexts, and for this pull request's threads",
         f.asked == [("checks", sha, {"gates": 15368, "review": 15368}), ("threads", number)], f.asked)
    code, f = flip(over, checks={"review": "running"})
    case("flip: a change the second reading found is printed as a refusal, not as a reading that failed",
         "REFUSED: what the decision read has changed" in f.out and "failed:" not in f.out, f.out)
    code, f = flip(over, fail={"checks"})
    case("flip: a second reading that fails merges nothing, and the gate is restored",
         (code, "merge" in f.calls, f.enforcement) == (1, False, "active"), (code, f.calls, f.out))
    code, f = flip(over, fail={"merge"})
    case("flip: a refused merge still restores the gate, and records nothing",
         (code, f.calls, f.enforcement) == (1, ["off", "checks", "threads", "merge", "on"], "active"), (code, f.calls, f.enforcement))
    code, f = flip(over, fail={"merge"}, merged=True)
    case("flip: a merge call that failed but landed is a merge, and is recorded",
         (code, f.calls) == (0, ["off", "checks", "threads", "merge", "on", "record"]), (code, f.calls))
    code, f = flip(over, fail={"merge"}, merged=True, merged_head="e" * 40)
    case("flip: a pull request merged at another head is somebody else's merge: refused, and nothing is recorded as waived",
         (code, "record" in f.calls) == (1, False) and "another head" in f.out, (code, f.calls, f.out))
    code, f = flip(over, fail={"merge"}, merged=True, merged_head="e" * 40, how="gh: timeout awaiting response")
    case("flip: a merge call that died, with the pull request merged at another head, is not this merge",
         (code, "record" in f.calls) == (1, False) and "MERGE STATE UNKNOWN" not in f.out, (code, f.calls, f.out))
    code, f = flip(over, fail={"merge", "pr-readback"})
    case("flip: a merge whose state cannot be read is exit 4, with the gate restored", (code, f.enforcement) == (4, "active"), (code, f.enforcement))
    code, f = flip(over, restore_fails=2)
    case("flip: a restore that fails is tried again", (code, f.enforcement, f.calls.count("on")) == (0, "active", 3), (code, f.calls))
    code, f = flip(over, restore_fails=3)
    case("flip: a gate that stays off is exit 3, and the merge is still recorded",
         (code, f.enforcement, f.calls[-1]) == (3, "disabled", "record"), (code, f.enforcement, f.calls))
    code, f = flip(over, fail={"gate-readback"})
    case("flip: a gate that cannot be read back counts as not restored", code == 3, code)
    code, f = flip(over, fail={"off"})
    case("flip: a ruleset that cannot be switched off merges nothing", (code, "merge" in f.calls, f.enforcement) == (1, False, "active"), (code, f.calls))
    case("flip: a refused switch-off is named as that, not as a failed merge",
         "switching the ruleset off failed" in f.out and "the merge call failed" not in f.out, f.out)
    code, f = flip(over, fail={"merge"})
    case("flip: a refused merge is named as that", "the merge call failed" in f.out and "switching the ruleset off failed" not in f.out, f.out)
    code, f = flip(over, restore_fails=3)
    case("flip: every refused restore is printed with the forge's answer", f.out.count("restoring the gate failed") == 3 and "refused" in f.out, f.out)
    code, f = flip(over, fail={"merge", "pr-readback"}, restore_fails=3)
    case("flip: a gate that stays off outranks an unknown merge state, and both are said",
         code == 3 and "MERGE STATE UNKNOWN" in f.out and "GATE NOT RESTORED" in f.out, (code, f.out))
    code, f = flip(over, fail={"record"})
    case("flip: a merge whose waiver record could not be posted is exit 6, and says what to post",
         (code, f.calls[-1], f.merged) == (6, "record", True) and "`review` (absent)" in f.out, (code, f.calls, f.out))
    code, f = flip(over, fail={"record"}, restore_fails=3)
    case("flip: a gate that stays off outranks a missing record", code == 3 and "THE WAIVER RECORD IS MISSING" in f.out, (code, f.out))
    code, f = flip(over, fail={"record"}, lands={"record"}, how="gh: timeout awaiting response")
    case("flip: a record whose write died but landed is read back, found, and not called missing",
         code == 0 and "the waiver record IS on the pull request" in f.out and "MISSING" not in f.out and f.reads.count("record-readback") == 1,
         (code, f.reads, f.out))
    code, f = flip(over, fail={"record", "record-readback"}, how="gh: timeout awaiting response")
    case("flip: a record whose write died and cannot be read back may be posted: exit 6 says to look before posting again",
         code == 6 and "MAY BE MISSING" in f.out and "IS MISSING" not in f.out, (code, f.out))
    code, f = flip(over, restore_fails=3, lands={"on"})
    case("flip: a restore that failed three times but landed is read back as active: the gate is on, exit 0",
         (code, f.enforcement) == (0, "active") and "GATE NOT RESTORED" not in f.out and "gate-readback" in f.reads, (code, f.reads, f.out))
    code, f = flip([], fail={"merge"}, how="gh: timeout awaiting response")
    case("flip: a merge call that died without an answer is exit 4, not a refusal", code == 4 and "MERGE STATE UNKNOWN" in f.out, (code, f.out))
    code, f = flip([], fail={"merge"})
    case("flip: a merge the forge refused is exit 1", code == 1 and "MERGE STATE UNKNOWN" not in f.out, (code, f.out))
    code, f = flip([], silent=True)
    case("flip: an answer without merged=true is not taken for a merge", code == 4 and "merged o/r" not in f.out, (code, f.out))
    code, f = flip(over, fail={"merge"}, how="gh: timeout awaiting response")
    case("flip: an unknown merge state says which waiver record is owed", code == 4 and "its waiver record is owed" in f.out
         and "`review` (absent)" in f.out and "record" not in f.calls, (code, f.calls, f.out))
    code, f = flip(over, fail={"merge", "pr-readback"})
    case("flip: a read-back that fails is printed with the forge's answer",
         "the read-back failed too: the forge refused the pr-readback" in f.out, f.out)
    code, f = flip(over, fail={"gate-readback"})
    case("flip: a gate that cannot be read back says why", "gate read back: unreadable (" in f.out, f.out)
    code, f = flip(over, fail={"off"}, lands={"off"}, how="gh: timeout awaiting response")
    case("flip: a switch-off that landed and then failed is undone: nothing merged, the gate restored and read back",
         (code, "merge" in f.calls, "on" in f.calls, f.enforcement) == (1, False, True, "active"), (code, f.calls, f.enforcement))
    code, f = flip(over, fail={"off"}, lands={"off"}, restore_fails=3)
    case("flip: a switch-off that landed and cannot be undone is exit 3",
         (code, f.enforcement) == (3, "disabled") and "GATE NOT RESTORED" in f.out, (code, f.enforcement, f.out))
    odd = ValueError("an answer nobody expected")
    code, f = flip(over, fail={"merge"}, error=odd)
    case("flip: a merge call that ends in an answer nobody expected is exit 4, with the gate restored",
         (code, f.enforcement) == (4, "active") and "MERGE STATE UNKNOWN" in f.out, (code, f.enforcement, f.out))
    code, f = flip(over, fail={"off"}, error=odd)
    case("flip: a switch-off that ends in an answer nobody expected merges nothing and leaves the gate on",
         (code, "merge" in f.calls, f.enforcement) == (1, False, "active"), (code, f.calls, f.enforcement))
    code, f = flip(over, fail={"merge", "pr-readback"}, error=odd)
    case("flip: a read-back that ends in an answer nobody expected is exit 4, not a crash", code == 4 and "the read-back failed too" in f.out, (code, f.out))
    code, f = flip(over, fail={"gate-readback"}, error=odd)
    case("flip: a gate read-back that ends in an answer nobody expected counts as not restored", code == 3, (code, f.out))
    code, f = flip(over, fail={"record"}, error=odd)
    case("flip: a record that ends in an answer nobody expected is exit 6", code == 6 and "THE WAIVER RECORD IS MISSING" in f.out, (code, f.out))
    code, f = flip(over, fail={"on"}, error=odd)
    case("flip: a restore that ends in an answer nobody expected is read back, and a gate that is off is exit 3",
         (code, f.enforcement) == (3, "disabled"), (code, f.calls, f.enforcement))
    try:
        twice = by_id([{"id": "a"}, {"id": "a"}], "twice")
    except Exception as e:
        twice = e
    cases.append(("flip: two threads with one id refuse the second reading: the readings cannot be compared",
                  isinstance(twice, kit.Refused) and "two with one id" in str(twice), repr(twice)))
    many = [{"id": f"t{i:02d}", "isResolved": False} for i in range(12)]
    named = drift(["x"], many, ["x"], [{**t, "isResolved": True} for t in many])
    cases.append(("flip: a second reading that finds many threads changed names the first ten by id, whole, and counts the rest",
                  len(named) == 1 and "t00, t01, t02, t03, t04, t05, t06, t07, t08, t09 and 2 more" in named[0] and "t10" not in named[0],
                  named))

    # --delete-branch, against a forge that answers from the captures of 2026-11-01: pull request K184, whose branch is the
    # base of the open pull request K185, the branch at 184's head, the merged pull request K188 and gh's error for its
    # deleted branch
    open_base, on_it, branch_ref = load("pull-request-base-of-a-stack.json"), load("pulls-on-a-branch.json"), load("git-ref.json")
    merged_gone = load("pull-request-merged.json")
    with open(os.path.join(fixtures, "gh-ref-not-found.txt"), encoding="utf-8") as f:
        not_found = f.read().strip()
    merged_base = dict(open_base, merged=True)  # edited: merged, as a deletion needs
    stacked_branch = open_base["head"]["ref"]

    class Stack:
        """A forge with one pull request, its head branch and the open pull requests on that branch; it records
        every call, and what was printed before the first write. `fail` names the calls that raise (a refusal,
        or no answer where `unanswered` names it), `lands` the failed writes that took effect all the same,
        and `ignore` makes a change of base that the forge answers and does not make."""

        def __init__(self, pr, stacked, exists=True, at=None, fail=(), lands=(), unanswered=(), ignore=False):
            self.pr, self.exists, self.at = pr, exists, at or branch_ref["object"]["sha"]
            self.stacked = json.loads(json.dumps(stacked))
            self.fail, self.lands, self.unanswered, self.ignore = set(fail), set(lands), set(unanswered), ignore
            self.calls, self.before, self.printed = [], None, None

        def error(self, what, path):
            if what in self.unanswered:
                return kit.Unanswered(f"gh api {path}: no answer within 120 s")
            return kit.Refused(f"`gh api {path}` exited 1: gh: Validation Failed (HTTP 422)")

        def gh_json(self, path):
            if path.endswith(f"/pulls/{self.pr['number']}"):
                self.calls.append(("pr",))
                return self.pr
            again = any(c[0] == "delete" for c in self.calls)
            self.calls.append(("ref",))
            if not again and "ref-first" in self.fail:
                raise kit.Refused(f"`gh api {path}` exited 1: gh: API rate limit exceeded (HTTP 403)")
            if again and "ref-again" in self.fail:
                raise self.error("ref-again", path)
            if not self.exists:
                raise kit.Refused(f"`gh api {path}` exited 1: {not_found}")
            return dict(branch_ref, object=dict(branch_ref["object"], sha=self.at))

        def gh_pages(self, path):
            again = any(c[0] == "list" for c in self.calls)
            self.calls.append(("list",))
            if not again and "list-first" in self.fail:
                raise kit.Refused(f"`gh api {path}` exited 1: gh: API rate limit exceeded (HTTP 403)")
            if again and "list-again" in self.fail:
                raise self.error("list-again", path)
            base = re.search(r"[?&]base=([^&]+)", path).group(1)
            return [p for p in self.stacked if p["base"]["ref"] == base]

        def send(self, path, payload, method="PUT"):
            if self.before is None:
                self.before = self.printed.getvalue()
            what, name = ("patch" if method == "PATCH" else "delete"), path.rsplit("/", 1)[-1]
            self.calls.append((what, name, payload.get("base")))
            landed = what not in self.fail or what in self.lands
            if landed and what == "patch" and not self.ignore:
                next(p for p in self.stacked if str(p["number"]) == name)["base"]["ref"] = payload["base"]
            if landed and what == "delete":
                self.exists = False
            if what in self.fail:
                raise self.error(what, path)
            return {} if what == "delete" else next(p for p in self.stacked if str(p["number"]) == name)

    def stack(pr=None, stacked=None, command=None, **how):
        """delete_branch against a Stack, or `command` through run, as the tool is called."""
        fake, g = Stack(pr or merged_base, on_it if stacked is None else stacked, **how), globals()
        saved = g["send"], kit.gh_json, kit.gh_pages, kit.repo
        g["send"], kit.gh_json, kit.gh_pages, kit.repo = fake.send, fake.gh_json, fake.gh_pages, (lambda: "o/r")
        try:
            with contextlib.redirect_stdout(io.StringIO()) as printed:
                fake.printed = printed
                code = attempt(run, command) if command else attempt(delete_branch, "o/r", fake.pr["number"])
        finally:
            g["send"], kit.gh_json, kit.gh_pages, kit.repo = saved
        fake.out = printed.getvalue()
        fake.writes = [c for c in fake.calls if c[0] in ("patch", "delete")]
        return code, fake

    code, f = stack()
    case("delete: the branch is deleted after the pull request on it has the merged pull request's base, and the list is read again first",
         len(on_it) == 1 and on_it[0]["base"]["ref"] == stacked_branch
         and (code, f.calls[2:]) == (0, [("list",), ("patch", "185", "main"), ("list",), ("delete", stacked_branch, None)])
         and f"deleted branch {stacked_branch}" in f.out, (code, f.calls, f.out))
    case("delete: before the first write the branch's head, each pull request on it with its undo, and its owner's notice are printed",
         f.before is not None and f"branch {stacked_branch} is at {branch_ref['object']['sha']}; to put it back: git push origin" in f.before
         and f"open pull request #185 \"{on_it[0]['title']}\": it is retargeted to main first" in f.before
         and f"gh api -X PATCH repos/o/r/pulls/185 -f base={stacked_branch}" in f.before
         and "may be another session's: tell its owner that its base is main" in f.before, f.before)
    case("delete: a Draft on the branch below its review cap is not named as unreviewed", "has had no review" not in f.out, f.out)
    code, f = stack(pr=open_base)
    case("delete: a pull request that is not merged is refused, and nothing is listed or written",
         open_base["merged"] is False and (code, f.calls) == (1, [("pr",)]) and f"pull request #184 is not merged: its branch {stacked_branch} is not deleted. Merge it with the merge tool first" in f.out,
         (code, f.calls, f.out))
    code, f = stack(pr=merged_gone, stacked=[], exists=False)
    case("delete: a branch the forge no longer has is already deleted, no error, and nothing is written",
         merged_gone["merged"] is True and "(HTTP 404)" in not_found and code == 0 and not f.writes
         and f"branch {merged_gone['head']['ref']} is already deleted" in f.out, (code, f.calls, f.out))
    code, f = stack(at="0" * 40)
    case("delete: a branch that holds commits the merge did not take is refused, and nothing is written",
         (code, f.writes) == (1, []) and "holds commits the merge did not take" in f.out
         and f"`git log {merged_base['head']['sha']}..{'0' * 40}`" in f.out, (code, f.calls, f.out))
    code, f = stack(fail={"ref-first"})
    case("delete: a first read of the branch that fails but for a 404 is a refusal, not a deleted branch, and nothing is written",
         isinstance(code, kit.Refused) and "(HTTP 403)" in str(code) and not f.writes and "already deleted" not in f.out, (code, f.calls, f.out))
    code, f = stack(fail={"list-first"})
    case("delete: a first list of the pull requests on the branch that fails is a refusal, and nothing is written",
         isinstance(code, kit.Refused) and "(HTTP 403)" in str(code) and not f.writes and f.before is None, (code, f.calls, f.out))
    forked = dict(merged_base, head=dict(merged_base["head"], repo=dict(merged_base["head"]["repo"], full_name="someone/Kurz")))  # edited: a fork
    code, f = stack(pr=forked)
    case("delete: a branch of another repository is refused, and nothing of it is read or written",
         (code, f.calls) == (1, [("pr",)]) and f"is in someone/Kurz, not in {merged_base['base']['repo']['full_name']}: nothing is deleted. "
         "The branch is for its own repository to delete" in f.out, (code, f.calls, f.out))
    code, f = stack(ignore=True)
    case("delete: a pull request that still has the branch as its base after the change refuses the deletion",
         (code, f.writes) == (1, [("patch", "185", "main")]) and f"pull request #185 still has the base {stacked_branch}" in f.out
         and "Run the command again" in f.out,
         (code, f.calls, f.out))
    two = on_it + [dict(on_it[0], number=186)]  # edited: a second pull request on the branch
    code, f = stack(stacked=two, fail={"patch"})
    case("delete: a refused change of base sends no further write, and the branch is not deleted",
         (code, f.writes) == (1, [("patch", "185", "main")]) and "#185 still has the base" in f.out and "#186 still has the base" in f.out,
         (code, f.calls, f.out))
    code, f = stack(fail={"patch", "list-again"}, unanswered={"patch", "list-again"})
    case("delete: bases not known after a write are exit 4, and the branch is not deleted",
         (code, f.writes) == (4, [("patch", "185", "main")]) and "BASES UNKNOWN" in f.out, (code, f.calls, f.out))
    code, f = stack(fail={"delete"}, lands={"delete"}, unanswered={"delete"})
    case("delete: a deletion whose answer is missing is read back, and a branch the forge no longer has is deleted",
         code == 0 and f"read back: branch {stacked_branch} IS deleted" in f.out, (code, f.calls, f.out))
    code, f = stack(fail={"delete"})
    case("delete: a deletion the forge refused is read back, and a branch that still exists is refused",
         (code, f.exists) == (1, True) and f"branch {stacked_branch} still exists" in f.out, (code, f.calls, f.out))
    code, f = stack(fail={"delete", "ref-again"}, lands={"delete"}, unanswered={"delete", "ref-again"})
    case("delete: a deletion whose answer and read-back are both missing is exit 4",
         code == 4 and "BRANCH STATE UNKNOWN" in f.out, (code, f.calls, f.out))
    code, f = stack(pr=dict(merged_base, base=dict(merged_base["base"], ref="trunk")))  # edited: a chain, merged into another branch
    case("delete: a chain keeps its order: the pull request on the branch gets the merged pull request's base, not main",
         ("patch", "185", "trunk") in f.writes and code == 0, (code, f.calls))
    code, f = stack(stacked=[dict(on_it[0], draft=False)])  # edited: Ready
    case("delete: a Ready pull request on the branch is named, since a change of base starts no review of its new diff",
         code == 0 and "pull request #185 is Ready: a change of base starts no review run, and its diff against main has had no review" in f.before,
         (code, f.before))
    code, f = stack(stacked=[dict(on_it[0], labels=[{"name": f"{kit.ROUND_LABEL}{kit.ROUND_CAP}"}])])  # edited: at the cap
    case("delete: a Draft on the branch at its review cap is named, since a change of base starts no review of its new diff",
         code == 0 and "pull request #185 is at its review cap: a change of base starts no review run" in f.before, (code, f.before))
    code, f = stack(command=["--delete-branch", "184", "--dry-run"])
    case("delete: a dry run, called as the command, prints what it would do and writes nothing",
         (code, f.writes) == (0, []) and f"dry run: would retarget 1 pull requests to main and delete branch {stacked_branch}" in f.out,
         (code, f.calls, f.out))
    case("call: --delete-branch takes one pull request, and --dry-run",
         [attempt(deletion, a) for a in (["--delete-branch", "184"], ["--delete-branch", "184", "--dry-run"])] == [(184, False), (184, True)])
    case("call: --delete-branch with anything else is not understood",
         [attempt(deletion, a) for a in (["--delete-branch"], ["--delete-branch", "x"], ["--delete-branch", "184", sha],
                                         ["184", "--delete-branch"], ["--delete-branch", "184", "--dry-run", "--dry-run"])] == [None] * 5)
    asked.clear()
    saved, kit.repo = kit.repo, no_forge
    try:
        with contextlib.redirect_stdout(io.StringIO()):
            got = attempt(run, ["--delete-branch", "184", "--over-red", spec])
    finally:
        kit.repo = saved
    case("call: a --delete-branch call that is not understood is usage, and asks the forge nothing", (got, asked) == (2, []), (got, asked))
    return kit.report(cases)


if __name__ == "__main__":
    if "--self-test" in sys.argv:
        sys.exit(self_test())
    try:
        sys.exit(run(sys.argv[1:]))
    except ANSWER_ERRORS as e:  # before any write: merge() handles what follows one
        print(f"REFUSED: could not check: {type(e).__name__}: {e}")
        sys.exit(1)
