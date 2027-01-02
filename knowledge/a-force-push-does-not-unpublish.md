---
name: a-force-push-does-not-unpublish
description: After a history rewrite GitHub still serves the old commits by SHA and lists the force push with "Compare changes" in the Activity view; only a fresh repository (or GitHub Support) removes them, and a clone made before the switch can publish the old history again with one push
metadata:
  type: reference
---

Rewriting the history and force-pushing does not take back what was published:

- GitHub's own guide on removing sensitive data says that after a force push the old commits
  remain reachable "directly via their SHA-1 hashes in cached views on GitHub" and through pull
  requests that reference them, until GitHub Support runs a garbage collection (read 2026-10-01).
- The repository's Activity view lists every force push and offers "Compare changes" for it, which
  shows what the push removed (GitHub docs, "Using the activity view", read 2026-10-01).

What does take it back: GitHub Support, or a fresh repository that gets only the cleaned history.

Giving the fresh repository the old name has a price. GitHub's guide on renaming a repository warns against reusing
the original name: once a new repository has it, the name no longer redirects to the renamed one
(read 2026-10-02). A clone or worktree made before the switch still holds the old history, and
since the switch its remote URL names the fresh repository. A push of any branch from it publishes that
history. The ruleset holds only `main`, and the old history has no pre-push hook.

**How to apply:**

- Before any work after such a switch: delete every clone and worktree made before it, or point
  its remote somewhere else.
- Treat every push to this repository as publication that cannot be withdrawn. A push publishes
  the branch, every commit's message, and the name and e-mail address of every commit's author
  and committer.
- For what a push publishes, the check runs before the push: `.githooks/pre-push` runs the tree
  gate over every commit about to be published, its message included (enable it once per clone
  with `git config core.hooksPath .githooks`; where it is off, HAZARD #4). It knows shapes
  (credentials, machine-bound strings, texts that tell who decided, workflow-skip literals, disallowed paths), not meaning.
  It reads the author and the committer of every commit, and the tagger of every annotated tag, and lets a
  no-reply address of GitHub's through and no other (`PUBLIC_ADDRESS` of `tools/kit.py`); `pr-title` reads the
  commits of a pull request the same way. GitHub's account settings would not hold
  it (GitHub docs "Blocking command line pushes that expose your personal
  email address", read 2026-10-03): "keep my email addresses private" changes only the address
  GitHub itself writes into web commits, and "block command line pushes that expose my email"
  rejects a push whose head commit's author address is one of the account's own; the committer
  field, earlier commits of the push, names, and any address not on the account still go out. The first of the two
  decides the address of a squash, which GitHub makes at the merge and no check here reads before.
- `user.email` alone does not change whose address a commit has: `GIT_AUTHOR_EMAIL` and
  `GIT_COMMITTER_EMAIL` of the shell win over it, and a shell of an agent can hold them.
- The title, the description and every comment of a pull request or an issue are public the
  moment they are submitted, and no check runs before that. `pr-title` reads the title, the
  description and the commit messages afterwards. Write them as carefully as a file.
- Content that only a reader can recognise, such as future plans, has no gate before the push.
  That is HAZARD #2. Do not write it into the working tree in the first place.
- If something was pushed that must not be public, do not reach for `--force`. Tell the owner: the
  options are GitHub Support or a fresh repository.
