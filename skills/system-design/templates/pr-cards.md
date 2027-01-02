# PR cards and deep dives

`scripts/build_prs.py` turns `prs/pr-NN.md` (one markdown file per PR) into milestone-grouped cards and one shared `<dialog>` that holds each PR's `deep dive`. Put this placeholder in the TDD's PR-order section, after the diagram:

```html
<!-- PR-CARDS -->
```

Each `prs/pr-NN.md`:

```markdown
---
milestone: "M1 · Short name"          # cards group under this, in first-seen order (becomes workstream title in plan/tasks.json)
milestone_note: "no visible change"   # optional tag beside the milestone name
title: Short PR title                 # optional; default: the H1 minus "PR N:"
change: One line on what changes      # optional; default: first sentence of ## Summary
rollback: How to undo it              # optional; default: the text after "Rollback:" in ## Summary
deps: 1, 2                            # mission stage deps: card numbers that must merge first; empty (`deps:`) = wave 1
writes: src/Thing/Repo.ts, new: src/Thing/New.ts  # repo-relative globs or `new: <path>` (becomes writeScope in plan/tasks.json)
size: S                               # stage size: XS | S | M | L | XL
merge_suggest: me                     # optional: me (default) | auto (written to plan/mission.json, never plan/tasks.json)
---
# PR 4: Short PR title

## Summary
What changes and why it is safe alone. Rollback: how to undo it.

## Code changes
| path:line | change |
|---|---|
| src/Thing/Repo.ts:664 | what changes there |

## Graph context
Sindri neighbors: callers, readers and writers of each touched symbol.

## Tests
- <test name>: what it proves (one list item per test; each becomes a TP row in doc.md and an acceptance entry in plan/tasks.json)

## Proof of Completion
### Objective
- <metric>: <baseline> -> <target> (check: <command>)
- <invariant that holds at HEAD> (check: <command>)

### Subjective
- (optional; include only when human visual/UX judgment is genuinely needed, e.g. HIG polish or overlay UX)
```

`## Proof of Completion` is required on every card, with at least one objective criterion. Without one `write_packet.py` writes nothing and names the cards. One item per line:

- `- <metric>: <baseline> -> <target> (check: <command>)` is a before and after. `→` works too.
- An item with no arrow is an invariant: baseline "not proven", target "holds at HEAD".
- `(check: ...)` is optional. An item that is only one backticked command is its own hint. A hint is display text only: nothing runs it.

The criteria go to `proof_criteria` in `packet.json`, `Proof:` lines in `doc.md` and the board card notes, and `proofCriteria` in `plan/mission.json`.

Old cards without `deps`, `writes`, and `merge_suggest` still build with `needs:` or legacy `size:` alone; `write_packet.py` skips generating `plan/` files for them. If any card declares `deps`, `writes`, or `merge_suggest`, every card must declare `deps`, `writes`, and `size`, or `write_packet.py` refuses and names the incomplete cards.

Screenshots of the pages a PR touches: pass `--shots shots.json`, a list of `{"prs": [4], "file": "shots/orders.png", "caption": "...", "page": "...", "route": "..."}` (`file` relative to the manifest). They render above the `deep dive`.
