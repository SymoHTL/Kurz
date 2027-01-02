---
name: diagram-design-change-playbook
description: Living diagram - the playbook that keeps a change to the design record from needing a correction later; checks before, during and after writing, each with its gate, HAZARD or judgment label
metadata:
  type: reference
---

Every correction the design record had needed by 2026-10-02 came from one of the checks below
being skipped: a sample that broke its own rule ([[samples-obey-the-rules-beside-them]]), a
guarantee without a mechanism ([[guarantee-needs-its-mechanism]]), and a sentence that stopped
being true when the document moved (the prototype was said to be "in this repository" after the
record had moved to one that never held it). The playbook puts those checks in the order in which
a change is written.

"Review rule design record" below is a section of `.review/review-rules.yaml`. The reviewer is
given one batch of the diff, so that rule covers what the batch shows and nothing else: a
reference in a section the change did not touch is never in front of it.

```mermaid
flowchart TD
    subgraph B["Before writing"]
        B1["was it decided? Otherwise it is a question, not a decision:
        ask it as a numbered question with options, costs and a lean. Judgment step"]
        B2["read the sections the change touches, every section that refers to them
        and the reference rules that cite them. Judgment step"]
        B3["a wish that cannot hold is contradicted in the reply, not recorded.
        Judgment step"]
        B4["read the change against the research entries on C#, Rust, Go, Elixir and Goose
        and name the finding it meets in the description, or say it meets none.
        Gate: review rule design record for the name; knowledge for the section each finding's
        verdict cites, which exists, and is there for a repeated, open or answered finding;
        that the change meets no other finding, and what the cited section says: judgment step"]
    end
    subgraph D["While writing"]
        D1["decided, assumed or open: each statement carries exactly one status.
        Gate: review rule design record"]
        D2["a guarantee names the failure it survives, its mechanism and its cost.
        Gate: review rule design record"]
        D3["each sample read against every rule in its section.
        Nothing runs it: HAZARD issue 1"]
        D4["a number comes from its source, with its conditions and a link.
        Recipe: reading-a-paper-for-evidence. Judgment step"]
        D5["no future plan, nothing machine-bound, and not who decided, when or in which words.
        Gate: tree gate for shapes, before the push only through the pre-push hook
        (the write-time hook reads the path alone, allowing or denying by where the file lies, and scans
        no content, so the patterns reach it nowhere; HAZARD issue 4 where either is off),
        in CI after publishing; future plans HAZARD issue 2"]
    end
    subgraph A["After writing"]
        A1["section numbers and cross-references still point at what they name, in the whole record:
        search the record for every number the change moved. Judgment step;
        the review rule sees only a stale number inside the changed lines"]
        A2["an answered question leaves Open in the same change: read the Open section, changed or not.
        Judgment step; the review rule sees it only when Open is in the diff"]
        A3["what the change makes untrue elsewhere is fixed in the same pull request.
        Judgment step"]
        A5["the reference follows in the same pull request: the status and the section
        of each rule the change answers, its cases, the error table.
        Gate: reference for the shape; that a rule says no more than its section
        is review rule reference"]
        A4["the gates, the pull request, the review: every gate of diagram-change-walk.
        The description names each decided item with its reason, and nobody's answer.
        Gate: review rule design record"]
    end
    B --> D --> A
```

## Update triggers

- A new knowledge entry records a correction to the design record: a node for the check that
  would have prevented it.
- The review rules for the design record in `.review/review-rules.yaml` change: the nodes that
  name that section as their gate.
- `tools/tree_gate.py` or `tools/kit.py` (its patterns) changes what is refused, or `.githooks/pre-push` or
  `.claude/settings.json` (which registers the write-time hook) changes: the node D5.
- A HAZARD issue that a node names (1, 2, 4) closes or opens: that node.
- A sample or a guarantee becomes checkable by a tool: the node names that tool as its gate.
- The statuses or the format of the reference change (`reference/00-about.md`,
  `tools/lint_reference.py`): node A5.
- A research entry is added (`knowledge/what-developers-dislike-in-*.md`,
  `knowledge/what-goose-does-for-speed.md`) or a finding's verdict changes: node B4.
