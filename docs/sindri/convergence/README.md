# Sindri & Agentic Workflow Convergence Roadmap

**Single entry point** tying the 6 new `/system-design` packets (`#5510`–`#5515`) and 6 Sindri stock workflow templates (`#5516`–`#5521`) directly into the active roadmaps:

- **Post-Boards Roadmap:** [#5261](https://github.com/jthorare/agentic-workflow/issues/5261) (`#5262`–`#5267`)
- **Sindri Boards Umbrella:** [#4912](https://github.com/jthorare/agentic-workflow/issues/4912) (`#4915`–`#4921`, spec [`2026-12-15-sindri-clawban-boards-design.md`](../../superpowers/specs/2026-12-15-sindri-clawban-boards-design.md))
- **PR Readiness & Production Verification:** [#5222](https://github.com/jthorare/agentic-workflow/issues/5222) (spec [`2026-12-16-pr-readiness-design.md`](../../superpowers/specs/2026-12-16-pr-readiness-design.md))

Open [`index.html`](./index.html) locally for the visual hub linking every working TDD, shareable TDD, and slide deck.

## Six System-Design Packets (`#5510`–`#5515`)

| Issue | Packet | PRs | Reconciles With | Docs |
|-------|--------|-----|-----------------|------|
| [#5510](https://github.com/jthorare/agentic-workflow/issues/5510) | **Executor MCP Layer, Compact Sindri Facade & Boot Diet** | 4 | `#4920` (PR 11 & D11), `#4239` | [doc.md](./executor-mcp-layer/doc.md) · [tdd.html](./executor-mcp-layer/tdd.html) · [tdd-share.html](./executor-mcp-layer/tdd-share.html) · [deck.html](./executor-mcp-layer/deck.html) |
| [#5511](https://github.com/jthorare/agentic-workflow/issues/5511) | **Sindri Control Plane Hardening** | 6 | `#4912`, `#4917`, `#4918`, `#4920` (PR 10), `#5222`, `#5248`, `#5252`, `#5260`, `#5264`, `#5379`, `#5046`, `#5444`, `#4240` | [doc.md](./sindri-control-plane-hardening/doc.md) · [tdd.html](./sindri-control-plane-hardening/tdd.html) · [tdd-share.html](./sindri-control-plane-hardening/tdd-share.html) · [deck.html](./sindri-control-plane-hardening/deck.html) |
| [#5512](https://github.com/jthorare/agentic-workflow/issues/5512) | **Agentic Workflow Lean Core (37→18) & Skill Convergence** | 5 | `#4040`, `#5249`, `#5506`, `#5267`, `#3787`, `#5266` | [doc.md](./aw-skills-lean-core/doc.md) · [tdd.html](./aw-skills-lean-core/tdd.html) · [tdd-share.html](./aw-skills-lean-core/tdd-share.html) · [deck.html](./aw-skills-lean-core/deck.html) |
| [#5513](https://github.com/jthorare/agentic-workflow/issues/5513) | **Judge Gate Calibration** | 4 | `#4248`, `#4257`, `#5266`, `#4240` | [doc.md](./judge-gate-calibration/doc.md) · [tdd.html](./judge-gate-calibration/tdd.html) · [tdd-share.html](./judge-gate-calibration/tdd-share.html) · [deck.html](./judge-gate-calibration/deck.html) |
| [#5514](https://github.com/jthorare/agentic-workflow/issues/5514) | **Sindri Orchestration Primitives & 6 Stock Templates** | 5 | `#5263`, `#5265`, `#5267`, `#5222` (Ph16–17), `#3787`, `#5398`, `#5411`, `#5266` | [doc.md](./sindri-orchestration-templates/doc.md) · [tdd.html](./sindri-orchestration-templates/tdd.html) · [tdd-share.html](./sindri-orchestration-templates/tdd-share.html) · [deck.html](./sindri-orchestration-templates/deck.html) |
| [#5515](https://github.com/jthorare/agentic-workflow/issues/5515) | **Tldraw Diagram Format Registry & DBChart ER Schemas** | 4 | `skills/system-design`, `config/voice/reply.md`, `config/packs/style/plain/voice.md` | [doc.md](./tldraw-diagram-format-registry/doc.md) · [tdd.html](./tldraw-diagram-format-registry/tdd.html) · [tdd-share.html](./tldraw-diagram-format-registry/tdd-share.html) · [deck.html](./tldraw-diagram-format-registry/deck.html) |

## Six Sindri Stock Workflow Templates (`#5516`–`#5521`, Parent `#5514`)

| Issue | Template ID | Trigger | Owner Touchpoint | Spec |
|-------|-------------|---------|------------------|------|
| [#5516](https://github.com/jthorare/agentic-workflow/issues/5516) | `linear-triage-to-spec-v1` | `linear.issue.labeled` / manual | 1-Q grill before Linear `Spec` publish | [pr-02.md](./sindri-orchestration-templates/prs/pr-02.md) |
| [#5517](https://github.com/jthorare/agentic-workflow/issues/5517) | `pr-babysitter-filtered-v1` | Filtered `github.pr.activity` | Single 3-rule merge-ready notify | [pr-02.md](./sindri-orchestration-templates/prs/pr-02.md) |
| [#5518](https://github.com/jthorare/agentic-workflow/issues/5518) | `campaign-coordinator-v1` | Campaign manifest + merge events | 50-PR digest roll-up (5-agent / 7-PR cap) | [pr-03.md](./sindri-orchestration-templates/prs/pr-03.md) |
| [#5519](https://github.com/jthorare/agentic-workflow/issues/5519) | `infra-gated-apply-v1` | `apply-manually` label / manual | Single-use `apr_<ulid>` after 0-destroy gate | [pr-04.md](./sindri-orchestration-templates/prs/pr-04.md) |
| [#5520](https://github.com/jthorare/agentic-workflow/issues/5520) | `post-deploy-verify-v1` | `github.pr.merged` | Green receipt or rollback `ask_owner` (`+10m`/`+3h`) | [pr-04.md](./sindri-orchestration-templates/prs/pr-04.md) |
| [#5521](https://github.com/jthorare/agentic-workflow/issues/5521) | `weekly-prompt-convergence-v1` | Weekly cron (`Mon 08:00`) | Weekly digest + staged local proposals | [pr-05.md](./sindri-orchestration-templates/prs/pr-05.md) |

## Delivery & Migration Sequencing

- **Migration numbering:** Boards M6/M7 (`#4920`/`#4921`) reserve `ledger.db` migrations `0026_memory_provenance.sql` and `0027_paired_devices.sql`. New `approval_tokens`, `command_receipts`, and `scheduled_timers` tables from `#5511` PR 2 and `#5514` PR 1 take the next sequential migration slot (`0028+`) when landing after M6/M7.
- **Recommended wave order:**
  1. **Wave 1 (Foundations, parallel):** `#5510` PR 1–2 (Executor + compact Sindri), `#5513` PR 1 (Judge replay harness), `#5512` PR 1–2 (script fixes + `simplify`), `#5515` PR 1–2 (15-format diagram registry + `.diagram.json` renderers).
  2. **Wave 2 (Control Plane & Primitives):** `#5511` PR 1–5 (PR watch filter, `ApprovalToken`, worktrees/WIP, collision radar, `ModelPicker` cache guard), `#5514` PR 1 (`invariant_gate`, `command_gate`, `schedule_once`), `#5515` PR 3–4 (DBChart ER schemas + voice/skill rollout).
  3. **Wave 3 (End-to-End Templates & Convergence):** `#5516`–`#5521` (6 stock workflow templates), `#5512` PR 3–5 (Linear intake + lean 18-skill core), `#5513` PR 2–4 (calibrated Judge gates), `#5511` PR 6 (`DecisionSheet` previews + `livingDocs`).
