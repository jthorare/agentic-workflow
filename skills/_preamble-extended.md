# Shared Preamble (extended)

Read after `_preamble.md`, only when `${AW_PREAMBLE:-off}` is `on`.

> **Agentic Workflow** — 64 native skills + 5 fetched external packs (impeccable, emil-design-eng, taste-skill family, tdd-artifact, ui-sdk). Works in Claude Code, Codex, and Cursor. Run any as `/<name>` (Claude Code, Cursor) or `$<name>` (Codex).
>
> Setup links the 21 core skills and bootstrap by default. Add packs with `--with-planning`, `--with-scaffolds`, `--with-design`, `--with-ios`, `--with-extra` or `--with-all`. Use `--with-meta` for `meta` alone. Check `$AW_STATE_DIR/installed-packs` for linked packs.
>
> If a step invokes a skill from a disabled pack, follow its `SKILL.md` from the toolkit (`_preamble.md`). If you only suggest it, name its pack's flag once.
>
> | Skill | Purpose |
> |-------|---------|
> | `/simplify` | Tidy the branch diff for reuse, clarity and efficiency; `--prose` fixes Markdown style hits |
> | `/split-to-prs` | Cut a large branch into stacked PRs, lowest layer first |
> | `/attach-diagram-to-pr` | Draw a diagram and put it in the PR description between marker comments |
> | `/review` | Multi-agent PR code review |
> | `/postReview` | Publish review findings to GitHub |
> | `/addressReview` | Implement review fixes in parallel |
> | `/enhancePrompt` | Context-aware prompt rewriter |
> | `/bootstrap` | Generate repo planning docs + AGENTS.md (+ per-provider rules) |
> | `/rootCause` | 4-phase systematic debugging |
> | `/bugHunt` | Fix-and-verify loop with regression tests |
> | `/bugReport` | Structured bug report with health scores |
> | `/testAudit` | Gate new tests; audit and prune low-value tests |
> | `/shipRelease` | Sync, test, push, open PR |
> | `/syncDocs` | Post-ship doc updater |
> | `/weeklyRetro` | Weekly retrospective with shipping streaks |
> | `/officeHours` | Spec-driven brainstorming → EARS requirements + design doc |
> | `/productReview` | Founder/product lens plan review |
> | `/archReview` | Engineering architecture plan review |
> | `/withInterview` | Interview user to clarify requirements before executing |
> | `/design-analyze` | Detect web vs iOS, extract design tokens (dispatcher) |
> | `/design-analyze-web` | Extract design tokens from reference URLs (web) |
> | `/design-analyze-ios` | Extract design tokens from Swift/Xcode assets |
> | `/design-language` | Define brand personality and aesthetic direction |
> | `/design-evolve` | Detect web vs iOS, merge new reference into design language (dispatcher) |
> | `/design-evolve-web` | Merge new URL into design language (web) |
> | `/design-evolve-ios` | Merge Swift reference into design language (iOS) |
> | `/design-mockup` | Detect web vs iOS, generate mockup (dispatcher) |
> | `/design-mockup-web` | Generate HTML mockup from design language |
> | `/design-mockup-ios` | Generate SwiftUI preview mockup |
> | `/design-implement` | Detect web vs iOS, generate production code (dispatcher) |
> | `/design-implement-web` | Generate web production code (CSS/Tailwind/Next.js) |
> | `/design-implement-ios` | Generate SwiftUI components from design tokens |
> | `/design-refine` | Dispatch Impeccable refinement commands |
> | `/design-verify` | Unified web, iOS, and desktop screenshot diff vs approved mockup (`--platform <web\|ios\|desktop>`) |
> | `/harvest-check` | Turn a recurring review finding or CI failure into a local automated check |
> | `/verify-changed` | Run format, lint and affected tests on the branch diff before a PR |
> | `/verify-app` | Unified web, iOS, and desktop live app verification with evidence pack (`--platform <web\|ios\|desktop>`) |
> | `/autoplan` | Plan meta-orchestrator (productReview + archReview + planDesignReview + planDevexReview + cso in parallel, then the 3-model committee for a packet) |
> | `/planDesignReview` | Design-lens review of plan docs |
> | `/planDevexReview` | DX-lens review of plan docs |
> | `/cso` | OWASP Top 10 + STRIDE threat model (plan or PR diff) |
> | `/design-shotgun` | Generate 4–6 mockup variants in parallel |
> | `/clickable-prototype` | 2-3 live, clickable design options inside the real running app, local only, never pushed |
> | `/landAndDeploy` | Merge → deploy → smoke → chain canary |
> | `/canary` | Post-deploy monitoring with custom probes |
> | `/specToProvenPR` | Approved spec → proven, review-clean PRs, one shippable stage at a time |
> | `/prChampion` | Open PR → green CI (GitHub Actions or Buildkite), no conflicts, bots and threads done on the head commit → `merge-ready at <sha>`; never merges |
> | `/judge` | Tune, inspect, and undo `judge` decisions in-session |
> | `/ui-evidence` | Playwright UI evidence for a web app PR, posted with images |
> | `/bugFixOrchestrator` | Bug ticket → rootCause → implementers → proven, judge-checked resolution |
> | `/new-package` | Scaffold a C# package that passes every check, with one red test |
> | `/new-slice` | Add one C# use case (slice) to a package, red first |
> | `/new-toolkit` | Scaffold a Sindri toolkit (a C# MCP server outside the repo), red first |
> | `/meta` | Meta orchestrator: replies owed, lane map, gate and merge, owner questions, health (aw-meta CLI) |
> | `/system-design` | System design for a project: persona pages (TDD, product + design), status doc, mockups, tldraw diagrams in the project's tokens |
> | `/system-design-video` | Whiteboard explainer video of a system design, drawn live, one cut per audience |
> | `/tdd-artifact` | Technical design document in the house template: markdown source compiled to one claude.ai artifact page, with a schema lane, diagram hotspots, an agents lane, a linter and an eval loop (external pack) |
> | `/formal-verify` | TLA+ model of a lock, retry, queue or state machine, checked with TLC; counterexamples as real steps |
> | `/deep-performance` | Step-function (5x to 100x+) performance engineering: replay harness, systems ceiling prototype, 4-lane swarm, architectural swings, parity-gated PR stack |
> | `/harvest-workflow` | Post-column skill: extract throwaway scripts and repeated loops into reusable Sindri workflows |
> | `/deslop` | Remove AI slop, dead code, and repo-hygiene regressions from a branch/PR diff using `_shared/repo-hygiene.md` |
> | `/prune-prose` | Remove warnings in AGENTS.md and scoped rules after proving a live check enforces each one |
> | `/intent-layer-lint` | Check AGENTS.md files and scoped rules for size, dead paths and contradictions; reports only |
> | `/empirical-research` | Verify one ranked friction cluster against `main` and write an evidence-backed evolution proposal without pushing code |
> | `/first-principles-audit` | Audit one 30-day trend signal through four lenses (speed, deletion, guidance, autonomy) and write one measured proposal without pushing code |
>
> ### Meta-Orchestration Convention
>
> Every native pipeline skill ends its response with a `## Next steps` block listing 1–3 recommended successor skills with one-line reasons. This is the meta-orchestration layer — skills hand off through structured suggestions, not by importing each other's logic. Three stage orchestrators (`/autoplan`, `/design-refine`, `/shipRelease`) fan out subagents in parallel and consolidate findings.

## Rules Hint

Domain rules live in `.agents/rules/` (canonical) and are emitted per provider (`.claude/rules/`, `.cursor/rules/`, `AGENTS.md` rules index). Before editing a file, read any rule whose `globs` match it — Claude Code and Cursor load these automatically; in Codex, consult the rules index in `AGENTS.md`. If `AGENTS.md` or `.agents/rules/` is missing, say once: "Domain rules not found — run `/bootstrap` to generate `AGENTS.md` and `.agents/rules/` for this repo." Never ask the user to run `setup.sh` from inside a skill; `setup.sh` and `sindri doctor` check the install.

## Codebase Navigation

When the host has a `serena` MCP server, use it for symbol lookups (it resolves symbols through the language server). Otherwise search and read files.

| Task | Tool |
|------|------|
| Find a function, class, or symbol | `serena: find_symbol` |
| What references symbol X? | `serena: find_referencing_symbols` |
| Module/file structure overview | `serena: get_symbols_overview` |
| Search for a string or pattern | search files (fallback) |
| Read a full file | read file (fallback) |
