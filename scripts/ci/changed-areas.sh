#!/usr/bin/env bash
# scripts/ci/changed-areas.sh — the CI path filter.
#
# Usage: changed-areas.sh <event-name> <base-sha> <base-ref> <default-branch>
#
# Prints GitHub step outputs (key=value lines) naming which areas a change
# touches, so each CI job can decide between real work and a no-op success:
#   bash=true|false      the bash tests need to run
#   dotnet=true|false    the .NET solution needs to build (spikes/ never counts)
#   tla=true|false       the TLA+ specs need a TLC run (specs/tla/, scripts/tlc-check.sh, skills/formal-verify/)
#   scaffold=true|false  the scaffold generators need their end-to-end run (what scripts/scaffold/e2e.sh reads)
#
# Anything other than a pull_request into the default branch with a known base
# runs everything: a filter that can't tell must not skip a check. A stacked PR
# (based on another branch) runs everything too, because when its parent merges
# GitHub retargets it without a new run, and a narrowed result would carry over.

print_all() {
  printf 'bash=true\ndotnet=true\ntla=true\nscaffold=true'
}

# Reads changed paths, NUL-separated (git diff -z), on stdin and prints the outputs.
# NUL separation means no quoting: a non-ASCII or oddly named path arrives verbatim.
classify_changes() {
  local bash=false dotnet=false tla=false scaffold=false file
  while IFS= read -r -d '' file || [ -n "$file" ]; do
    [ -n "$file" ] || continue
    case "$file" in
      # Drain the rest of stdin: returning early on a long diff would kill git with
      # SIGPIPE, and under pipefail the step fails with exit 141.
      .github/*|scripts/ci/*|.nvmrc) print_all; cat >/dev/null; return 0 ;;
    esac
    case "$file" in
      spikes/*) continue ;;  # throwaway spike projects: no area, never the dotnet job
    esac
    # scripts/scaffold/e2e.sh scaffolds packages and a toolkit in a tree of HEAD and builds them: the generators, what they
    # read and edit, the root build settings, and the projects a generated one references (the suite walks those
    # references). Aw.Architecture.Tests references every package: only its own files count, the .NET job builds the rest.
    case "$file" in
      scripts/scaffold/*|scripts/check-deps.mjs|scripts/deps/*|schemas/deps.schema.json|deps.yaml) scaffold=true ;;
      config/lib/locks.sh|config/lib/heavy-config.sh|.gitignore|AgenticWorkflow.slnx|global.json|nuget.config) scaffold=true ;;
      .editorconfig|*/.editorconfig|*Directory.*.props|*Directory.*.targets|BannedSymbols*.txt|CodeMetricsConfig.txt) scaffold=true ;;
      src/Aw.Analyzers/*|src/Aw.Kernel/*|src/Aw.Kernel.Telemetry/*|src/Redaction/*|src/Toolkit/*) scaffold=true ;;
      tests/Aw.Kernel.Testing/*|tests/Aw.Architecture.Tests/*) scaffold=true ;;
    esac
    case "$file" in
      scripts/dotnet-verify-packages.sh) dotnet=true ;;  # the .NET job runs it; its bash test runs below
      # the .NET job fetches the pins (sha256 check) and its Temporal tests and the Sindri host smoke run them
      binaries.lock) dotnet=true; bash=true ;;
      scripts/binaries-lock.sh) dotnet=true ;;  # the .NET job fetches with it; its bash test runs below
      # global.json also pins the devcontainer's base image, which a bash suite checks (repo-templates).
      global.json|docs/devcontainer.md) bash=true ;;
    esac
    case "$file" in
      # An AGENTS.md map in a subfolder and its CLAUDE.md link compile into nothing: sync-rules.sh --check reads them.
      src/*/AGENTS.md|src/*/CLAUDE.md) bash=true ;;
      .githooks|.githooks/*|config/*|scripts/*|providers/*|setup.sh|skills/*|.agents/*|AGENTS.md|CLAUDE.md|.claude/*|.cursor/*|.devcontainer/*|.serena/*|Dockerfile.serena*|.env.example|docs/csharp/*|docs/reference/env-vars/*|.vale.ini|.vale/*)
        bash=true ;;
      src/*|tests/*|schemas/packets/*|*.cs|*.csproj|*.props|*.targets|*.slnx|global.json|nuget.config|.editorconfig|BannedSymbols*.txt|packages.lock.json|.config/dotnet-tools.json)
        dotnet=true ;;
    esac
    case "$file" in
      specs/tla/*|scripts/tlc-check.sh|skills/formal-verify/*) tla=true ;;  # the TLA+ job (scripts/tlc-check.sh); scripts/ and skills/ also run the bash tests below
    esac
    case "$file" in
      # The dotnet job's hook-contract steps run these suites against the built aw-hook, and read these files; bash-tests.sh leaves them to it.
      config/hooks/*|config/policy/*|config/settings.json|config/statusline.sh|config/lib/locks.sh|config/lib/heavy-config.sh|config/lib/tests/*|scripts/replay/*|scripts/retry-guard-capture.sh|scripts/tests/replay-hooks.test.sh|scripts/tests/retry-guard-capture.test.sh)
        dotnet=true ;;
    esac
    case "$file" in
      # scripts/ci/lane-budgets.mjs groups test projects by deps.yaml package; check-deps and check-rules read it too
      deps.yaml) dotnet=true; bash=true ;;
      # lane-budgets.mjs reads deps.yaml through this parser (scripts/* already runs the bash tests)
      scripts/deps/*) dotnet=true ;;
      schemas/packets/*) ;;  # the packet schemas belong to Aw.Packets (its golden test, the dotnet area above)
      # Aw.Evidence's lock interop tests source it: the C# lock adapter and the shell tools share one lock format
      config/lib/locks.sh|config/lib/heavy-config.sh) dotnet=true ;;
      # The dotnet job also runs the bash suites that build a .NET tool (bash-tests.sh leaves them to it).
      config/lib/tests/sindri-cs-hook-surface.test.sh) dotnet=true ;;
      scripts/forge-fixture.sh|scripts/tests/forge-fixture.test.sh) dotnet=true ;;
      scripts/cutover-clean-ts.sh|scripts/tests/cutover-clean-ts.test.sh) dotnet=true ;;
      .agentic-workflow/commands.json) bash=true ;;  # commands-json.test.sh and aw-commands.test.sh read this repo's catalog
      schemas/*|rules/*) bash=true ;;  # check-deps and check-rules (and their suites) read these
      # scripts/tests/ci-lane-budgets.test.sh checks lane-budgets.mjs against these numbers
      tests/Aw.Kernel.Testing/Lanes.cs) bash=true ;;
      # the launcher checks (check-launcher.mjs, check-profile-doc.mjs) read these; docs/csharp/* already sets bash=true above
      src/Sindri/Aw.Sindri.Core/Profile/*) dotnet=true; bash=true ;;
      tests/fixtures/launcher/*|config/launcher/*|schemas/launcher.schema.json) bash=true ;;
      # scripts/tests/code-index-fixture.test.sh runs the code-index fixture checks (dotnet comes from tests/*)
      tests/fixtures/code-index/*) bash=true ;;
      # check-fleet.mjs (and its suite) validate the fleet state schema's fixtures and the /proc-shaped sessions tree; both sit under tests/ (dotnet) too
      # config/hooks/tests/fleet-state.test.sh feeds the hook the real payloads under tests/fixtures/fleet-input/
      tests/fixtures/fleet/*|tests/fixtures/fleet-input/*|tests/fixtures/sessions/*) bash=true ;;
    esac
  done
  printf 'bash=%s\ndotnet=%s\ntla=%s\nscaffold=%s' "$bash" "$dotnet" "$tla" "$scaffold"
}

main() {
  local event="$1" base="$2" base_ref="${3:-}" default_branch="${4:-}"
  if [ "$event" != "pull_request" ] || [ -z "$base" ] || [ -z "$default_branch" ] \
     || [ "$base_ref" != "$default_branch" ]; then
    print_all
    return 0
  fi
  # --no-renames lists both sides of a move, so a file moved out of a package still
  # selects it; -z turns off path quoting (core.quotePath) for non-ASCII names.
  git diff --no-renames --name-only -z "$base" HEAD | classify_changes
}

if [ "${BASH_SOURCE[0]}" = "$0" ]; then
  set -euo pipefail
  main "${1:-}" "${2:-}" "${3:-}" "${4:-}"
  echo
fi
