# Status — `sindri-control-plane-hardening`

- **State**: Draft packet authored and script-verified (ready for tldraw SVG export and review).
- **Packet root**: `/Users/joi/.agentic-workflow/jthorare-agentic-workflow/system-design/sindri-control-plane-hardening`
- **Owner**: Joi
- **PR count**: 6 PRs across 3 milestones + 2 closing sweeps (Performance sweep, Bug sweep).

## Reconciled Issues & Open PRs
| Area | Reconciled Issues / PRs | Target PR |
|---|---|---|
| PR watch filtering, 90s debounce & `pr_wait` | `#4912`, `#4917` (M3 PR 6), `#5379`, `#5046`, `#5444` | PR 1 |
| Owner/Minion inbox split, `ApprovalToken`, `ColdSwitchBrief`, human-only `AnswerQuestionService` | `#4918`, `#5222`, `#5252`, `#5260`, open PRs `#5472`, `#5474`, `#5475`, `#5466` | PR 2 |
| `OneOffWorktrees` `origin/main` default, `--reuse-clean` pool & 5/7 WIP caps | `#5248`, net-new WS3a | PR 3 |
| Layer-0 file & Terraform-root `WorktreeCollisionRadar` | `#5264` | PR 4 |
| `ModelPicker` in `GraphWorkflow`, risk floors, `PromptCacheSwitchGuard` & 0.10x cache-read budget | `#4920` (PR 10), `#4240` | PR 5 |
| Inline PNG/SVG/HTML previews in `DecisionSheet`, `sindri artifact attach --pr` & git `livingDocs` | Net-new WS7b/c | PR 6 |

## Open Decisions
- **Q1**: Keep full 90s debounce on `changes_requested` reviews vs immediate flush.
- **Q2**: Warn on shared Terraform `modules/` overlaps while hard-blocking exclusive roots (`backend.tf` / `.terraform.lock.hcl`) vs blocking all `.tf` directories.
- **Q3**: Allow 1 audited overflow slot for human `--bypass-wip` / `priority: urgent` hotfixes above the default 5/7 WIP cap.

## Artifacts Written
- `tdd.html`
- `status.md`
- `share/story.json`
- `prs/pr-01.md` .. `prs/pr-06.md`
- `diagrams/{overview,approval-lifecycle,routing-guard,pr-dag}.mmd` + `diagrams/colors.json`
