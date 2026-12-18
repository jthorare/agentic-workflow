# Judge Gate Calibration — Status

- **Packet slug:** `judge-gate-calibration`
- **Title:** Judge Gate Calibration: Transcript Replay, Wake Batching, Ask-Check & Trait Dedup
- **Tracker issues:** Updates `#4248` (Judge hook tuning), `#5266` (closed-loop Judge calibration), `#4240`; PR 1 closes `#4257` (Judge transcript replay eval suite).
- **Stage:** Engineering TDD, 4 PR cards, 4 Mermaid diagrams, and share story authored and script-verified. Ready for tldraw SVG export and style/share build.

## Telemetry baseline (5,154 real sessions)

| Gate | Baseline signal | Calibrated target |
|---|---|---|
| `wake-gate` | 594 `send` vs 3 `batch` (99.5% wake rate) | `<35%` immediate sends; 100% blocker recall |
| `ask-check` | 12,236 `ask` vs 4,839 `continue` (71.7% interrupt rate; 64.7% trivial/small tasks) | `<20%` interrupt rate; 100% mutating-action recall |
| `brief-scope` | 1,573 `ready` vs 38 `missing` (97.6% rubber-stamp) | Opt-in (`--with-scope-gate`); `>85%` PreRule pass when enabled |
| `trait-check` | 3.64M calls; Edit `MinProb` 0.6; warn exits `2` | `<400k` calls; Edit `MinProb` 0.8; `0%` warn exit `2` |

## Verified codebase surfaces

- `src/Judge/Aw.Judge.Core/Questions/WakeGateQuestion.cs` (`Definition`, `PreRule`, `FallbackRules`, `Urgent`)
- `src/Judge/Aw.Judge.Core/Questions/AskCheckInput.cs` & `AskCheckQuestion.cs` (`PreRule`, `Prompt`, `DenyList`)
- `src/Judge/Aw.Judge.Core/Questions/BriefScopeInput.cs` & `BriefScopeQuestion.cs` (`PreRule`, `ExemptAgentTypes`)
- `src/Judge/Aw.Judge.Core/Traits/Trait.cs` & `src/Judge/Aw.Judge.Infrastructure/Traits/TraitFileParser.cs`
- `src/Judge/Aw.Judge.Features/CheckTraits/CheckTraitsService.cs`, `TraitWorkspace.cs`, `TraitVerdicts.cs`
- `src/Judge/Aw.Judge.Host/Commands/TraitCheckCommand.cs` & `QuestionCommand.cs`
- `config/hooks/send-gate.sh`, `config/hooks/done-gate.sh`, `config/hooks/scope-gate.sh`, `config/hooks/trait-check.sh`, `config/hooks/outbox-flush.sh`
- `scripts/install-trait-check.sh`, `scripts/install-scope-gate.sh`, `providers/lib.sh`, `setup.sh`

## Packet artifacts

- `tdd.html` — Engineering TDD (summary, ROI plan, architecture, design, EARS requirements, PR order + closing sweeps, questions, decisions)
- `prs/pr-01.md` .. `prs/pr-04.md` — 4 milestone-grouped PR cards with verified `file:line` citations and test plans
- `diagrams/overview.mmd`, `diagrams/gate-pipeline.mmd`, `diagrams/replay-loop.mmd`, `diagrams/pr-dag.mmd`, `diagrams/colors.json`
- `share/story.json` — Shareable TDD and eng-review deck source (`user_facing: false`, 4 visual slides)

## Open decisions

- **Q1 (Joi):** `ask-check` small-diff bypass cutoff — 25 lines (`agent default`) vs 40 lines.
- **Q2 (Joi):** `send-gate.sh` 90s debounce key — `(session, sender, recipient)` vs `(session, recipient)`.
- **Q3 (Joi):** `covered_by_linter` detection — config file + dependency check (`agent default`) vs config file alone.

## Locked decisions

- **D1:** Land PR 1 sanitized replay suite (`#4257`) before any hook/threshold edits (`#4248`, `#5266`).
- **D2:** Keep bash hook contract frozen across Claude, Codex, and Cursor.
- **D3:** Make `brief-scope` opt-in via `./setup.sh --with-scope-gate`.
- **D4:** Reserve `trait-check` exit code `2` strictly for `severity: block` findings.
