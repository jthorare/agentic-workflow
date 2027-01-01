# Mission Stage Plans (`plan/*.json`)

When PR cards (`prs/pr-NN.md`) declare mission stage keys, `scripts/write_packet.py` validates the stage graph with `scripts/lint_mission.py` and writes three mission files under `$SD/plan/`, recording them in `packet.json`:

- `plan/tasks.json` — stage graph in `TaskPlan` shape (`schemas/packets/tasks.schema.json`): one task per PR card (`S1`, `S2`, ...), workstreams from `milestone`, `deps`, `size`, `writeScope`, `acceptance`, and `proofOfCompletion`.
- `plan/mission.json` — mission `goal`, stage card paths (`cards`), and `mergeSuggest` (`me` or `auto`, never written to `plan/tasks.json`).
- `plan/decisions.json` — owner D-decisions (`D1`, `D2`, ...) extracted from `status.md`.

## Card Fields (`templates/pr-cards.md`)

- `deps:` — card numbers this PR builds on (`deps:` or `deps: none` for wave 1).
- `writes:` — repo-relative globs or `new: <path>` entries (`writeScope`).
- `size:` — `XS`, `S`, `M`, `L`, or `XL`.
- `merge_suggest:` — optional `me` (default) or `auto`.
- `## Proof of Completion` — required `### Objective` list (deterministic command, test suite, benchmark budget, or real-app verification `pack.json` at HEAD) and optional `### Subjective` list (only when human visual/UX judgment is truly required).

## Validation (`scripts/lint_mission.py`)

Run standalone any time:

```bash
python3 -I "$S/scripts/lint_mission.py" "$SD" [--shared-file <glob>]... [--print-stages]
```

Checks: no dependency cycles (names all stages and the cycle path), no unknown dependencies, no two unordered stages sharing a write path outside `--shared-file`, valid card paths (<= 64 KiB, confined to `$SD`), non-blank goal, and non-empty `proofOfCompletion.objective` on every stage. Legacy packets whose cards omit `deps`, `writes`, and `merge_suggest` build without generating `plan/` files; mixed packets with incomplete stage cards are refused with the incomplete cards named.
