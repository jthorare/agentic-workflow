---
description: Skill structure, preamble, output folders, packs
globs:
  - "skills/**"
  - "bootstrap/**"
paths:
  - "skills/**"
  - "bootstrap/**"
alwaysApply: false
---

# Skills Rules

## Skill Structure

Every skill lives in its own directory with a `SKILL.md` manifest:

```
skills/<name>/
├── SKILL.md          # Required: manifest + instructions
└── *.md              # Optional: subagent prompts, templates
```

`bootstrap/` follows the same structure (it's a skill, just in a different directory).

## SKILL.md Format

```yaml
---
name: skillName
description: One-sentence description of what this skill does
argument-hint: [optional argument syntax]
allowed-tools: Bash(git *), Bash(ls *), Agent, Read, Write, Glob, Grep, Skill
---
```

After the frontmatter closing `---`, add the two-line preamble reference (see Preamble below).

`allowed-tools` uses Claude Code tool names; Codex and Cursor ignore it. Skill **body text** must be provider-neutral: name capabilities (**Ask the user**, **Spawn a subagent**, **Dispatch in parallel**, **Invoke skill `<name>`**, `mcp: <server>/<tool>`) rather than Claude tool names. The capability → tool map for Claude Code, Codex, and Cursor lives in `skills/_shared/capabilities.md`.

## Shared Fragments (SHARED_DIR)

Shared skill fragments live in `skills/_shared/`. Reference them through the toolkit root `AW_TOOLKIT`, never through a provider's skills dir. Its default is the stable toolkit symlink, so an installed toolkit behaves as before; a plugin copy of `skills/` (and the skill evals) set `AW_TOOLKIT` to their own root:

```bash
TOOLKIT="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}"          # default: symlink to this repo, created by setup.sh
SHARED_DIR="${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared"
```

Never write a bare `$HOME/.agentic-workflow/toolkit` or `~/.agentic-workflow/toolkit` in `skills/`, `bootstrap/` or `config/voice/`. Never hand-spell a per-repo output path (`~/.agentic-workflow/<repo-slug>/...`, `$HOME/.agentic-workflow/$REPO_SLUG/...`) in `skills/`: write `$AW_DIR/...`, which `skills/_shared/repo-slug.sh` sets (source it in every bash block that uses `$AW_DIR`; shell state does not persist). `scripts/check-skills-toolkit.sh` fails on both (SKILLS-TOOLKIT-001, -002); `scripts/skills-toolkit-rewrite.sh` fixes them and is idempotent.

## Skill evals

Spec: `docs/superpowers/specs/2026-10-25-skill-revamp-evals-design.md` (issue #1107). It has the tiers, the graders and the spend rules; this section is only what you need while editing.

Layout, one directory per skill:

```
evals/<skill>/routing/<case>/{prompt.md|case.yaml, graders/*.md}
evals/<skill>/behaviour/<case>/{prompt.md|case.yaml, graders/*.md}
evals/<skill>/fixture.sh                  # builds the made-up repo; runs in a temp dir
evals/<skill>/graders/_selftest/<grader>.{pass,fail}.{txt,files,tools}
evals/<skill>/status.md                   # "key: value" lines: fire_rate, delta, last_run (YYYY-MM-DD), pr
evals/{_lib,mocks,plugin,stubs}/          # shared helpers, MCP mocks, the plugin shell, stub gh / curl / git
```

Every skill gets 4 cases (tier D skills 3):

| Case | Kind | Checks |
|------|------|--------|
| `<skill>-natural-1`, `<skill>-natural-2` | routing | two different phrasings that should fire the skill (`skill-fired` grader) |
| `<skill>-near-miss` | routing | a request for the closest sibling; the skill must NOT fire (`skill-not-fired`) |
| `<skill>-forced` | behaviour | "use the `<skill>` skill on ..." and grade what it does |

The routing gate reads the `*-natural-N` and `*-near-miss` names: natural cases must fire at least 50% of the time, the near miss 0%. Rename one and the gate stops seeing it.

Rules:

- Builders run only `scripts/skill-evals.sh --selftest`, `--dry-run`, `--lint-descriptions` and `--status`. They call no model. The lane lead runs real runs, and only through the script (a hand-typed `claude plugin eval` skips the spend tally and the scrubbed environment).
- The cap is $60 a day, shared by lanes. A run over it exits 2 and nothing is spent.
- Before a real run, read `git diff origin/main -- 'evals/**/*.sh'`. The scripts there run on the box with the lead's login.
- A new stub is a new file under `evals/stubs/`. Never edit an existing stub to make a case pass.
- Fixtures are made up: no real company, customer, work app, repo or person.
- A new grader gets a pass and a fail reply in `graders/_selftest/` in the same commit.

## Sindri blocks (`block.yaml`)

A skill Sindri can chain has `skills/<name>/block.yaml` beside its `SKILL.md` (author guide: `docs/csharp/sindri-skills.md`; schema: `schemas/skill-block.schema.json`).

- Its `## Result block` holds exactly one fenced `aw-result` block: a JSON example of the result. The manifest's outputs read its top-level keys (`from: verdict`) or an artifact by file name (`artifacts[resolution.md]`), so the example lists both.
- Under `AW_RESULT_SKILL=<this skill>` the skill writes the result to `AW_RESULT_FILE` with the same keys as the block, and a question goes in `"waiting"` (a non-empty string), never AskUserQuestion. `scripts/check-skill-requires.sh` checks that the Result block says so.
- `node scripts/check-skill-blocks.mjs` checks every manifest against its SKILL.md (ids, args, outcomes, outputs, fact keys). Quote a flow-map label that has a comma.
- Each block has two eval cases, `<skill>-sindri-done` and `<skill>-sindri-waiting`.

## Preamble

The shared preamble lives in one file, `skills/_preamble.md`. Every SKILL.md references it instead of embedding a copy:

```markdown
<!-- preamble -->
**Before anything else:** read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble.md` and follow it (provider capability map, reply voice). If `${AW_PREAMBLE:-off}` is `on`, also read `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_preamble-extended.md` (skill index and codebase navigation).
```

Design skills add a second reference to `skills/_design-preamble.md` (`<!-- design-preamble -->`). Edit the shared file directly — there is nothing to propagate. `AW_PREAMBLE` defaults to `off` (saving 7.6 KB per invocation); set `AW_PREAMBLE=on` to load `_preamble-extended.md` / `_design-preamble-extended.md`.

## Byte Ratchet & Public Hygiene

`scripts/check-skill-requires.sh` enforces:
- Every new or edited `SKILL.md` must stay at or under **25 KB** (`25600` bytes); slimmed orchestrators (`skills/review/SKILL.md`, `skills/bugFixOrchestrator/SKILL.md`) stay at or under **18 KB** (`18432` bytes). Move detailed sub-guides, tables, and CLI examples into `references/*.md` loaded on demand.
- The 7 untouched legacy `>25 KB` skills are locked at strict no-growth caps in `scripts/skill-size-ratchet.txt`; once one shrinks to `<= 25600` bytes, drop it from the ratchet.
- Every concrete `references/<file>.md` named in a `SKILL.md` must exist on disk.
- Private internal domains (`vitalizecare`, `vitalize.care`) are forbidden anywhere under `skills/**` and `evals/**`.

The preamble points the agent at `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/skills/_shared/capabilities.md` for the capability → tool map, then:
1. Resolves the repo-slug output directory `$AW_DIR/` (set and created by `skills/_shared/repo-slug.sh`)
2. Points at `_preamble-extended.md` for the skill index and the domain rules check (`AGENTS.md` + `.agents/rules/`, or legacy `.claude/rules/`)

A skill never checks the install and never asks the user to run `setup.sh`. `setup.sh` checks it at the end of each run: every skill of the installed packs (see Skill Packs) is linked in every registered provider's skills dir. A pack the user left off is not checked, so a core-only install passes. If only rules are missing, suggest `/bootstrap`.

## Repo Slug Derivation

Used by all skills for output directory naming:

```bash
REMOTE_URL=$(git remote get-url origin 2>/dev/null || echo "")
if [ -n "$REMOTE_URL" ]; then
  REPO_SLUG=$(echo "$REMOTE_URL" | sed 's|.*[:/]\([^/]*/[^/]*\)\.git$|\1|;s|.*[:/]\([^/]*/[^/]*\)$|\1|' | tr '/' '-')
else
  REPO_SLUG=$(basename "$(pwd)")
fi
```

Result: `org-repo` (e.g., `myorg-myrepo`). All output paths use `$AW_DIR/<domain>/`.

## Output Directories

| Domain | Skills | Path |
|--------|--------|------|
| Reviews | `/review`, `/postReview`, `/addressReview` | `reviews/` |
| Investigations | `/rootCause` | `investigations/` |
| Bug fixing | `/bugFixOrchestrator` | `bugfix/<ticket-slug>/` |
| QA | `/bugHunt`, `/bugReport`, `/testAudit` | `qa/` (`testAudit` writes to `qa/test-audit/`) |
| Releases | `/shipRelease`, `/landAndDeploy`, `/canary`, `/syncDocs` | `releases/` |
| Retrospectives | `/weeklyRetro` | `retros/` |
| Planning | `/officeHours`, `/productReview`, `/archReview`, `/planDesignReview`, `/planDevexReview`, `/autoplan` | `plans/` (`officeHours` and `autoplan` write to `plans/<feature>/`) |
| System design | `/system-design` | `system-design/<slug>/` (status.md, pages/, diagrams/, mockups/, shots/) |
| Design | `/design-mockup`, `/design-verify`, `/design-shotgun` | `design/` (`design-shotgun` writes to `design/shotgun/`) |
| Prototypes | `/clickable-prototype` | `prototypes/<slug>/` (brief.md, probe.mjs, shots/) |
| Verification | `/verify-app` | `verification/` |
| Simplify | `/simplify` | `simplify/` (lens findings) |
| Stacked PRs | `/split-to-prs` | `split/<branch-slug>/` (plan.md) |
| PR diagrams | `/attach-diagram-to-pr` | `diagrams/<pr>/` (source, rendered image, new body) |
| Security | `/cso` | `security/` |
| Videos | `/system-design-video` | `videos/<design>/<persona>/` |
| Formal verification | `/formal-verify` | `formal-verify/<slug>/` (<Module>.tla, .cfg, .witness.cfg, properties.md, report.md) |
| Performance | `/deep-performance` | `deep-performance/<slug>/` (baseline.json, ceiling.md, swarm/, parity.md, report.md) |
| Workflow harvesting | `/harvest-workflow` | `harvest/` (harvest records and offline draft specs) |
| Agent instructions | `/intent-layer-lint` | `intent-layer/` (lint reports) |
| Empirical research | `/empirical-research`, `/first-principles-audit` | `research/` (verified evolution proposals; the audit writes `strategic-<theme id>-<date>.md`) |

Skills that output files always write to `$AW_DIR/<domain>/` — never to the project directory.

## Skill Pipeline

Skills flow into each other — each writes artifacts that downstream skills auto-discover:

```
officeHours → autoplan ⟨productReview · archReview · planDesignReview · planDevexReview · cso(plan)⟩
   → design-analyze → design-language → design-shotgun → design-mockup → design-implement → design-refine → design-verify
                                        ^                                       (orchestrates impeccable + emil + taste)
                               design-evolve (anytime)
   → cso (pre-ship security check — recommended; manual or hook-gated, see skills/cso/SKILL.md § Pre-ship integration)
   → review → rootCause → bugHunt → shipRelease → landAndDeploy → canary → syncDocs → weeklyRetro
   verify-app (anytime — standalone verification of running app)
```

## Meta-Orchestration

Three stage orchestrators fan out subagents in parallel and consolidate findings:

| Orchestrator | Stage | Fans out to |
|---|---|---|
| `/autoplan` | Plan | `productReview` + `archReview` + `planDesignReview` + `planDevexReview` + `cso(plan)` |
| `/design-refine` | Design | impeccable (umbrella) + emil-design-eng (reference) + taste-skill family (style packs) |
| `/shipRelease` | Ship | auto-chains → `landAndDeploy` → `canary` → `syncDocs` |

Every native pipeline skill ends its response with a `## Next steps` block listing 1–3 recommended successor skills with one-line reasons. Skills compose through structured suggestions and filesystem hand-off, not by importing each other's logic.

## Bootstrap Skill

`bootstrap/SKILL.md` generates documentation for any repo. Standard output:
- `planning/*.md` — up to 17 Pivot-pattern docs
- A trimmed `AGENTS.md` (under 80 lines) with Required Context, Tech Stack, Commands, Merge Gate, Commits, and a pointer to `.agents/rules/`
- A `.agents/rules/` directory with glob-scoped rule files (frontmatter `description`, `globs`, `paths` (same list), `alwaysApply`) inferred from the repo's actual structure
- Links and index created by `${AW_TOOLKIT:-$HOME/.agentic-workflow/toolkit}/scripts/sync-rules.sh`: `.claude/rules` → `.agents/rules` (dir symlink), `.cursor/rules/<name>.mdc` → `.agents/rules/<name>.md` (per-file symlinks), `CLAUDE.md` → `AGENTS.md`, and the Rules Index table inside `AGENTS.md` (for Codex)

When writing the bootstrap AGENTS.md template, do not include Skills tables or Key Patterns — those belong in rule files. AGENTS.md should be a navigation document, not a reference manual. `.claude/rules` and `.cursor/rules/*.mdc` are symlinks into `.agents/rules/` — edit the canonical file; re-run `sync-rules.sh` only after adding or removing a rule.

## Adding a New Skill

1. Create `skills/<name>/SKILL.md` with YAML frontmatter
2. Add the preamble reference (see Preamble) immediately after the frontmatter `---`
3. Write the skill's steps after the preamble, using capability phrases from `skills/_shared/capabilities.md` (not Claude tool names) and `$SHARED_DIR` for shared fragments
4. Add the skill name to exactly one pack in `providers/skill-packs.sh` (see Skill Packs); `providers/tests/skill-packs.test.sh` fails on a skill dir in no pack or in two
5. Add the skill to the skills table in `_preamble-extended.md`
6. Update the skill count in the `skills/` line of `docs/reference/repo-map.md`
7. Re-run `./setup.sh` (with the pack's flag when it is not core) so the skill is linked into every installed provider's skills dir

A skill that ships a helper binary adds it to `scripts/install-cs.sh` (the table of published binaries and its no-argument check), not to `setup.sh`; there is no per-skill Node build.

## Skill Packs

Every skill name and description a provider loads costs tokens in every session, so `setup.sh` links only the packs it is asked for (#4927). The lists live in `providers/skill-packs.sh`; `setup.sh` and `providers/install-skills.sh` both read them.

| Pack | Flag | Skills |
|------|------|--------|
| `core` | always | The daily skills: `simplify`, `split-to-prs`, `attach-diagram-to-pr`, `rootCause`, `bugHunt`, `officeHours`, `withInterview`, `enhancePrompt`, `review`, `postReview`, `addressReview`, `prChampion`, `specToProvenPR`, `shipRelease`, `landAndDeploy`, `canary`, `harvest-check`, `verify-changed`, `verify-app`, `ui-evidence`, `empirical-research`, plus `bootstrap` (21 + `bootstrap`) |
| `planning` | `--with-planning` | Plan reviews and design docs: `autoplan`, `productReview`, `archReview`, `planDesignReview`, `planDevexReview`, `cso`, `system-design`, `system-design-video`, `formal-verify` (9) |
| `scaffolds` | `--with-scaffolds` | The C# generators: `new-package`, `new-slice`, `new-toolkit` (3) |
| `design` | `--with-design` (also turns on `external`) | The web and desktop design pipeline: `design-analyze`, `design-language`, `design-mockup`, `design-implement`, `design-refine`, `design-shotgun`, `design-verify` and their web members, plus `clickable-prototype` (13) |
| `ios` | `--with-ios` | `design-*-ios` (4). The pack also carries the `xcodebuildmcp` MCP server (macOS) and Claude's `swift-lsp` plugin, both on macOS only: off means setup removes that MCP registration from every provider |
| `extra` | `--with-extra` | Rarely used skills: `bugReport`, `meta`, `judge`, `bugFixOrchestrator`, `testAudit`, `syncDocs`, `weeklyRetro`, `deep-performance`, `harvest-workflow`, `deslop`, `intent-layer-lint`, `prune-prose`, `first-principles-audit` (13). `--with-meta` links `meta` alone |
| `external` | `--with-external`, `--with-design` | The fetched packs: impeccable, emil-design-eng, taste-skill, tdd-artifact, ui-sdk. Off means they are not fetched either |

### Retired Skills Migration

| Retired skill | Replacement |
|---|---|
| `/verify-web`, `/verify-ios`, `/verify-desktop` | `/verify-app --platform <web\|ios\|desktop>` |
| `/design-verify-web`, `/design-verify-ios`, `/design-verify-desktop` | `/design-verify --platform <web\|ios\|desktop>` |
| `/ui-before-after` | `/ui-evidence` (or a private repo-local skill) |

`--with-all` turns on every pack: use it for CI and for anything that needs every skill linked. Skill evals stage `skills/` directly and never depend on the packs.

A core skill that hands off to a skill in another pack (`canary` to `syncDocs`, `rootCause` to `formal-verify`) still works on a core install. `skills/_preamble.md` tells the agent to read the missing skill's `SKILL.md` through the toolkit link, which holds every skill.

Each run decides the packs on its own. A run without `--with-design` unlinks the design skills a previous run linked:
1. It removes a symlink only when it points into this toolkit (a native skill) or into `$AW_STATE_DIR/external-skills/` (an external pack that is off).
2. It never removes a real directory or a symlink to anywhere else, even under a skill's name.
3. Its last lines name every skill it unlinked, grouped by pack, with the flag that links each one again.
4. It writes the packs it installed to `$AW_STATE_DIR/installed-packs`, one per line. `providers/install-skills.sh` links the same packs into a separate agent home (`core` when the file is missing).

## Symlink Installation

`setup.sh --providers claude,codex,cursor` (default: detect installed CLIs) installs skills for each provider via `providers/<name>/install.sh`, and records each installed provider in `$HOME/.agentic-workflow/providers` — one `<name> <skills-dir>` line per provider. It also creates `$HOME/.agentic-workflow/toolkit` as a symlink to this repo.

Skills are installed as symlinks into every registered provider's skills dir:
```
<skills-dir>/<name>/      → <repo>/skills/<name>/
<skills-dir>/bootstrap/   → <repo>/bootstrap/
$HOME/.agentic-workflow/toolkit → <repo>
```

| Provider | Skills dir |
|----------|-----------|
| Claude Code | `~/.claude/skills/` |
| Codex | `~/.codex/skills/` (Codex also reads `~/.agents/skills/`) |
| Cursor | `~/.cursor/skills/` (Cursor also reads `~/.agents/skills/` and `~/.claude/skills/`) |

Always read the registry rather than hard-coding a provider path. `setup.sh` manages symlinks with collision detection and stale-skill cleanup. The `install_skill()` function handles: up-to-date (skip), same-repo refresh, different-repo collision (prompt), real-directory collision (prompt).

External packs (`pbakaus/impeccable`, `emilkowalski/skill`, `Leonxlnx/taste-skill`, `heyitsalec/tdd-artifact`) are cloned at pinned commits (per `EXTERNAL_PINS.env`) into `~/.agentic-workflow/external-skills/<repo>/`. Their `skills/*/` (or `.claude/skills/*/`) subdirs are symlinked into each provider's skills dir alongside native ones. Native symlinks pointing into this repo always win on name collision — external pack skills with matching names are skipped with a warning. Use `./scripts/refresh-external-pins.sh` to bump pinned SHAs to upstream HEAD.
