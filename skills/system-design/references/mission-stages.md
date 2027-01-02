# Mission Stage Plans (`plan/*.json`)

When PR cards (`prs/pr-NN.md`) declare mission stage keys, `scripts/write_packet.py` validates the stage graph with `scripts/lint_mission.py` and writes three mission files under `$SD/plan/`, recording them in `packet.json`:

- `plan/tasks.json` — stage graph in `TaskPlan` shape (`schemas/packets/tasks.schema.json`): one task per PR card (`S1`, `S2`, ...), workstreams from `milestone`, `deps`, `size`, `writeScope`, `acceptance`, and `proofOfCompletion`.
- `plan/mission.json` — mission `goal`, stage card paths (`cards`), `mergeSuggest` (`me` or `auto`, never written to `plan/tasks.json`), and `proofCriteria` (every card's criteria, in card order, then the three of the post-ship audit in `skills/_shared/closing-sweeps.md`; `schemas/packets/mission.schema.json`).
- `plan/decisions.json` — owner D-decisions (`D1`, `D2`, ...) extracted from `status.md`.

## Card Fields (`templates/pr-cards.md`)

- `deps:` — card numbers this PR builds on (`deps:` or `deps: none` for wave 1).
- `writes:` — repo-relative globs or `new: <path>` entries (`writeScope`).
- `size:` — `XS`, `S`, `M`, `L`, or `XL`.
- `merge_suggest:` — optional `me` (default) or `auto`.
- `## Proof of Completion` — required on every card, with or without stage keys: a `### Objective` list (a before and after, or an invariant) and an optional `### Subjective` list (only when human visual/UX judgment is truly required).

## Proof criteria

Item syntax: `- <metric>: <baseline> -> <target> (check: <command>)`. `→` works too.

- No arrow: an invariant. `metric` is the item's text, `baseline` is "not proven", `target` is "holds at HEAD". An arrow without a `<metric>:` before it reads the same way.
- A trailing `(check: ...)`, or an item that is only one backticked command, becomes `displayCheckHint`. It is display text only and is never executed.
- Labelled bullets work too: `- **Objective before -> after metric 1 (cost):** text`, `- **Subjective sign-off:** `false`` (a value starting with false, no or none adds nothing), and `- **Deterministic check command:** ...` (the hint for objective criteria that have none).

Each criterion is `{metric, baseline, target, kind, displayCheckHint?}` with `kind` `objective` or `subjective`.

## Validation (`scripts/lint_mission.py`)

Run standalone any time:

```bash
python3 -I "$S/scripts/lint_mission.py" "$SD" [--shared-file <glob>]... [--print-stages]
```

Checks: no dependency cycles (names all stages and the cycle path), no unknown dependencies, no two unordered stages sharing a write path outside `--shared-file`, valid card paths (<= 64 KiB, confined to `$SD`), non-blank goal, non-empty `proofOfCompletion.objective` on every stage, and `proofCriteria` in `plan/mission.json` with at least one objective criterion (`MISSION-PROOF-002`) besides an objective one each for live delivery, sprawl and performance (`MISSION-PROOF-003`). Legacy packets whose cards omit `deps`, `writes`, and `merge_suggest` build without generating `plan/` files; mixed packets with incomplete stage cards are refused with the incomplete cards named.
