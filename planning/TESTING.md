# Testing Strategy

## Overview

Each test sets up its own state: SQLite-backed suites open a temp file, and suites that touch files use a temp directory (temp git repos, transcript fixtures, a scratch `HOME`). No test shares state with another or touches the real `~/.agentic-workflow`.

The C# tests (xUnit v3 on Microsoft.Testing.Platform) follow `.agents/rules/csharp-testing.md`: TDD order, the `unit`, `integration` and `heavy` lanes with their time budgets, fakes with contract tests, builders, golden files and the architecture tests. The bash suites follow `.agents/rules/testing.md`. There is no TypeScript test infrastructure.

## Running Tests

Run `bash scripts/verify-changed.sh` before each push. It builds and tests only what your diff affects. CI does the same for the pull request, and runs the whole solution on main every 6 hours. A local `--solution` run is only for a held change or a repair of main.

```bash
dotnet test --solution AgenticWorkflow.slnx --filter-trait "Lane=unit" --ignore-exit-code 8          # unit lane
dotnet test --solution AgenticWorkflow.slnx --filter-trait "Lane=integration" --ignore-exit-code 8   # integration lane
dotnet test --solution AgenticWorkflow.slnx --filter-not-trait "Lane=heavy" --ignore-exit-code 8     # everything but containers, browsers and index builds
node scripts/ci/lane-budgets.mjs                                                                     # after a Release build: each package's lane wall clock vs its budget
bash scripts/ci/bash-tests.sh                                                                        # every tracked bash suite
tests/ui-checks/run-e2e.sh --build                                                                   # heavy, by hand only: the boards end to end on the real serve, Temporal and app (docs/testing/board-e2e.md)
tests/ui-checks/phone-e2e.sh --build                                                                 # by hand only: the phone app paired over ssh with two scratch Sindris (docs/testing/phone-e2e.md)
```

The full list, with what each suite covers, is in `docs/testing/bash-suites.md`.

## CI on main

`.github/workflows/ci.yml` runs on pull requests and merge groups, not on a push to main. It builds, tests and formats what the change can reach. `scripts/ci/affected-projects.mjs` decides that from the project files. A change that can reach everything, such as `Directory.Packages.props`, a lock file, `deps.yaml` or `ci.yml`, runs the whole solution. To run the whole solution on every pull request again, set the repository variable `AW_CI_FULL_SOLUTION` to `1`.

The aim is a result in under 12 minutes, so the .NET work is split over runners that don't wait for each other:

| Job | What |
|---|---|
| `dotnet` | the one build with every analyzer, where warnings are errors |
| `dotnet-tests` | the C# tests, one runner per shard. Each builds its own projects without the analyzers |
| `dotnet-hooks` | the judge and `aw-hook` published, the hook contracts, the bash suites that build a .NET tool |
| `dotnet-sandbox` | the tests that need bubblewrap, and the Sindri host smoke |
| `dotnet-aot` | the NativeAOT smokes of the other packages |
| `dotnet-format` | the format check of the changed files, or of the whole solution when a format rule changed |

`scripts/ci/plan-jobs.mjs` chooses the jobs and puts each test project into one shard. A new test project goes to the shard `others`. `Aw.Sindri.Tests` runs on two runners: one takes the namespaces in `SPLIT`, the other everything else. When a shard takes over 9 minutes, give its slowest project a shard of its own in `SHARDS`.

Main has three workflows of its own:

| Workflow | When | What |
|---|---|---|
| `main-build.yml` | each push | the restore and the `-warnaserror` build, so a main that doesn't compile turns red soon |
| `main-watch.yml` | every 6 hours | every C# test, the sandbox tests and the whole format check; keeps the test reports for 14 days |
| `nightly-heavy.yml` | 03:00 UTC | the NativeAOT smokes, the hook contracts (the one with sindri is in `main-watch.yml`), the scaffold generators and each package's lane times |

The last two open an issue when they fail. They run no bash suite, TLA+ spec or gate check on main: `scripts/main-watch.sh --full` on the linux computer does (`docs/teams/protocol.md` section 6).

A test that reads a file at run time isn't in the build graph. If the file is outside `src/` and `tests/`, add it to `READ_AT_RUN_TIME` in `scripts/ci/affected-projects.mjs`. Otherwise only `main-watch.yml` finds the break.

When you merge or close a pull request, `.github/workflows/ci-cancel.yml` cancels its `ci.yml` run that is still going. The two files share one concurrency group.

## Skill evals

Skills have their own tests, apart from the C# and bash suites. `scripts/skill-evals.sh` runs `claude plugin eval` on each skill's cases in `evals/` (spec `docs/superpowers/specs/2026-10-25-skill-revamp-evals-design.md`).

- **What they measure.** Routing: how often the skill fires on a natural prompt (fire rate), and that it stays quiet on a near miss. Behaviour: the score of a forced run with the skill minus the same run without it (the delta).
- **Where they run.** By hand, by the lane lead or the owner. They spend shared model usage, so no CI job runs them and builders never do. A run is capped at $60 a day.
- **What CI covers.** `bash scripts/tests/skill-evals.test.sh` tests the runner against a stub `claude`: flags, exit codes, the staged rewrite, the spend tally and the token scrub. `scripts/skill-evals.sh --selftest --all` checks every case file and grader without a model.

## Coverage Policy

Coverage is earned through real tests; nothing is hidden with an ignore annotation. The C# build's coverage and mutation targets are the ones in the `csharp-testing` rule and the spec it cites.

## Writing New Tests

1. C#: write the failing test first, in `tests/Aw.<Pkg>.Tests/<Slice>/` (`/new-slice` generates it red).
2. Bash: add `scripts/tests/<name>.test.sh` (or under `config/**/tests/`), point `HOME` and `AW_STATE_DIR` at a `mktemp -d` directory, and add the suite to `scripts/ci/bash-tests.sh` and the list in `docs/testing/bash-suites.md`.
