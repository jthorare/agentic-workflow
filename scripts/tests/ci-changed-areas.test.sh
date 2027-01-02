#!/usr/bin/env bash
# Tests for scripts/ci/changed-areas.sh — the CI path filter. A wrong answer here
# either skips a check that should run or runs everything on a docs change.
set -euo pipefail

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$DIR/../ci/changed-areas.sh"

expect() {
  local name="$1" files="$2" want="$3" got
  # classify_changes reads git's -z output: NUL-separated paths.
  got="$(printf '%s' "$files" | tr '\n' '\0' | classify_changes | grep -E '^(bash|dotnet|tla)=')"
  if [ "$got" != "$want" ]; then
    printf 'FAIL: %s\n--- want\n%s\n--- got\n%s\n' "$name" "$want" "$got"
    exit 1
  fi
  echo "PASS: $name"
}

expect "docs-only change runs nothing area-specific" \
  "$(printf 'docs/readme.md\nplanning/TESTING.md\n')" \
  "$(printf 'bash=false\ndotnet=false\ntla=false')"

expect "an AGENTS.md map below src/ and its CLAUDE.md link run the bash tests, not dotnet" \
  "$(printf 'src/Sindri/AGENTS.md\nsrc/Sindri/Aw.Sindri.Ui/CLAUDE.md\n')" \
  "$(printf 'bash=true\ndotnet=false\ntla=false')"

expect "the command catalog runs the bash tests (commands-json.test.sh checks it)" \
  ".agentic-workflow/commands.json" \
  "$(printf 'bash=true\ndotnet=false\ntla=false')"

expect "a tracked git hook runs the filename guard" ".githooks/pre-push" "$(printf 'bash=true\ndotnet=false\ntla=false')"

expect "a hook change runs the bash tests and dotnet (its hook-contract step runs the suites against the built aw-hook)" \
  "$(printf 'config/hooks/tests/run-native.sh\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=false')"

expect "the statusline, the hooks' shared libraries or the hook-contract test also run dotnet" \
  "$(printf 'config/statusline.sh\nconfig/policy/policy.json\nconfig/lib/locks.sh\nconfig/lib/tests/judge-cs-hook-surface.test.sh\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=false')"

for f in config/lib/tests/sindri-cs-hook-surface.test.sh scripts/forge-fixture.sh scripts/tests/forge-fixture.test.sh \
         scripts/cutover-clean-ts.sh scripts/tests/cutover-clean-ts.test.sh; do
  expect "$f also runs dotnet, whose job runs the suites that build a .NET tool" "$f" "$(printf 'bash=true\ndotnet=true\ntla=false')"
done

expect "another config/lib change runs bash tests only" \
  "$(printf 'config/lib/json-config.sh\n')" \
  "$(printf 'bash=true\ndotnet=false\ntla=false')"

expect "a devcontainer or .env.example change runs the bash tests (their checks are bash suites)" \
  "$(printf '.devcontainer/Dockerfile\n.env.example\n')" \
  "$(printf 'bash=true\ndotnet=false\ntla=false')"

expect "a sharded C# doc or dotenv catalog change runs the bash tests (check-doc-budgets and check-env-example)" \
  "$(printf 'docs/csharp/sindri/cli-core.md\ndocs/reference/env-vars/sindri.env\n')" \
  "$(printf 'bash=true\ndotnet=false\ntla=false')"

expect "a Serena config or Dockerfile.serena change runs the bash tests" \
  "$(printf '.serena/project.yml\nDockerfile.serena-csharp\n')" \
  "$(printf 'bash=true\ndotnet=false\ntla=false')"

expect "an SDK pin change runs dotnet and the bash tests (the devcontainer pin check)" \
  "$(printf 'global.json\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=false')"

expect "the devcontainer doc runs the bash tests (repo-templates checks its wording)" \
  "$(printf 'docs/devcontainer.md\n')" \
  "$(printf 'bash=true\ndotnet=false\ntla=false')"

expect "a schema or rule record change runs the bash tests (their checks' suites copy them; deps.yaml is below)" \
  "$(printf 'schemas/rule-record.schema.json\nrules/engineering/csharp/method-length.yaml\n')" \
  "$(printf 'bash=true\ndotnet=false\ntla=false')"

expect "the shared lock library runs dotnet too (Evidence's lock interop tests source it)" \
  "$(printf 'config/lib/locks.sh\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=false')"

expect "the launcher checks' inputs run the bash tests (check-launcher.mjs and check-profile-doc.mjs suites)" \
  "$(printf 'tests/fixtures/launcher/manifest.json\nconfig/launcher/builtins.json\nschemas/launcher.schema.json\ndocs/csharp/sindri-profile.md\ndocs/csharp/sindri-launcher.md\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=false')"

expect "the fleet fixtures and the sessions tree run the bash tests (check-fleet.mjs reads them) and dotnet (the C# readers will)" \
  "$(printf 'tests/fixtures/fleet/claude-code/stop.json\ntests/fixtures/sessions/proc/211/stat\nschemas/fleet-state.schema.json\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=false')"

expect "the sessions doc alone runs bash only" \
  "$(printf 'docs/csharp/sindri-sessions.md\n')" \
  "$(printf 'bash=true\ndotnet=false\ntla=false')"

expect "SindriProfile.cs runs bash and dotnet" \
  "$(printf 'src/Sindri/Aw.Sindri.Core/Profile/SindriProfile.cs\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=false')"

expect "WorkflowSettings.cs (any Profile record) runs bash and dotnet" \
  "$(printf 'src/Sindri/Aw.Sindri.Core/Profile/WorkflowSettings.cs\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=false')"

expect "a launcher doc alone runs bash only" \
  "$(printf 'docs/csharp/sindri-launcher.md\n')" \
  "$(printf 'bash=true\ndotnet=false\ntla=false')"

expect "a C# change runs dotnet only" \
  "$(printf 'src/Aw.Kernel/Result.cs\nDirectory.Packages.props\n')" \
  "$(printf 'bash=false\ndotnet=true\ntla=false')"

expect "an AOT smoke script or its expected output runs dotnet" \
  "$(printf 'src/Aw.Kernel.AotSmoke/run.sh\nsrc/Aw.Kernel.Data.AotSmoke/expected.txt\n')" \
  "$(printf 'bash=false\ndotnet=true\ntla=false')"

expect "a packet JSON Schema change runs dotnet (its golden test compares it with the records)" \
  "$(printf 'schemas/packets/tasks.schema.json\n')" \
  "$(printf 'bash=false\ndotnet=true\ntla=false')"

expect "a .NET tool manifest change runs dotnet" \
  "$(printf '.config/dotnet-tools.json\n')" \
  "$(printf 'bash=false\ndotnet=true\ntla=false')"

expect "deps.yaml or its parser runs dotnet (lane budgets group test projects by package) and the bash tests" \
  "$(printf 'deps.yaml\nscripts/deps/yaml.mjs\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=false')"

expect "Lanes.cs also runs the bash tests (ci-lane-budgets checks lane-budgets.mjs against its numbers)" \
  "$(printf 'tests/Aw.Kernel.Testing/Lanes.cs\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=false')"

expect "the NuGet supply-chain script runs dotnet (where CI runs it) and bash (its test)" \
  "$(printf 'scripts/dotnet-verify-packages.sh\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=false')"

expect "a binaries.lock pin runs dotnet (it fetches and sha256-checks the pins, and its Temporal tests and host smoke run them) and bash (its test)" \
  "$(printf 'binaries.lock\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=false')"

expect "the binaries.lock script runs dotnet (where CI fetches with it) and bash (its test)" \
  "$(printf 'scripts/binaries-lock.sh\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=false')"

expect "the Vale config and style run the bash tests (check-prose.test.sh runs them)" \
  "$(printf '.vale.ini\n.vale/styles/Aw/Slop.yml\n')" \
  "$(printf 'bash=true\ndotnet=false\ntla=false')"

expect "spike projects never run dotnet" \
  "$(printf 'spikes/aot/Spike.csproj\nspikes/aot/Program.cs\nspikes/Directory.Build.props\n')" \
  "$(printf 'bash=false\ndotnet=false\ntla=false')"

expect "a workflow change runs everything" \
  "$(printf '.github/workflows/ci.yml\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=true')"

expect "another workflow or a template runs the bash tests: no pull request's run starts it" \
  "$(printf '.github/workflows/nightly-heavy.yml\n.github/CODEOWNERS\n.github/pull_request_template.md\n')" \
  "$(printf 'bash=true\ndotnet=false\ntla=false')"

expect "a Node version change runs everything" \
  "$(printf '.nvmrc\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=true')"

expect "a CI script change runs everything" \
  "$(printf 'scripts/ci/bash-tests.sh\n')" \
  "$(printf 'bash=true\ndotnet=true\ntla=true')"

expect "a TLA+ spec, its runner or the formal-verify skill runs the TLC job (the last two also run the bash tests)" \
  "$(printf 'specs/tla/LedgerProjector/LedgerProjector.tla\n')" \
  "$(printf 'bash=false\ndotnet=false\ntla=true')"

expect "the TLC runner and its test run the bash tests; the runner also runs the TLC job" \
  "$(printf 'scripts/tlc-check.sh\nscripts/tests/tlc-check.test.sh\n')" \
  "$(printf 'bash=true\ndotnet=false\ntla=true')"

expect "the formal-verify skill runs the TLC job and the bash tests" \
  "$(printf 'skills/formal-verify/scripts/tlc.sh\n')" \
  "$(printf 'bash=true\ndotnet=false\ntla=true')"

expect "a lookalike prefix is not an area" \
  "$(printf 'judgement/notes.md\n')" \
  "$(printf 'bash=false\ndotnet=false\ntla=false')"

# The whole output of a change that only the bash tests need, and of one that runs everything.
SHELL_ONLY="$(printf '%s=false\n' dotnet tla scaffold judge_hooks tool_suites dotnet_full sandbox)"
SHELL_ONLY="$(printf 'bash=true\n%s' "$SHELL_ONLY" | sed $'s/^dotnet_full/aot_packages=\\\ndotnet_full/')"$'\nprojects=\nsandbox_projects='
EVERYTHING="$(printf '%s=true\n' bash dotnet tla scaffold judge_hooks tool_suites dotnet_full sandbox)"$'\naot_packages=\nprojects=\nsandbox_projects='

# A throwaway git repo with git's defaults pinned on (rename detection, quoted
# paths), so the real `main` diff is exercised, not just classify_changes.
scratch_repo() {
  local repo; repo="$(mktemp -d)"
  git -C "$repo" init -q
  git -C "$repo" config user.email ci@example.invalid
  git -C "$repo" config user.name ci
  git -C "$repo" config diff.renames true
  git -C "$repo" config core.quotePath true
  mkdir -p "$repo/scripts" "$repo/docs"
  printf 'echo db\n' > "$repo/scripts/db.sh"
  printf '# readme\n' > "$repo/docs/readme.md"
  git -C "$repo" add -A && git -C "$repo" commit -qm base
  echo "$repo"
}

test_rename_out_of_an_area_selects_the_area() {
  local repo base got
  repo="$(scratch_repo)"; base="$(git -C "$repo" rev-parse HEAD)"
  git -C "$repo" mv scripts/db.sh docs/db.sh && git -C "$repo" commit -qm move
  got="$(cd "$repo" && main pull_request "$base" trunk trunk)"
  rm -rf "$repo"
  [ "$got" = "$SHELL_ONLY" ] \
    || { echo "FAIL: a rename out of scripts/ must select bash, got: $got"; exit 1; }
  echo "PASS: test_rename_out_of_an_area_selects_the_area"
}

test_non_ascii_filename_in_an_area_selects_the_area() {
  local repo base got
  repo="$(scratch_repo)"; base="$(git -C "$repo" rev-parse HEAD)"
  printf 'echo e\n' > "$repo/scripts/$(printf '\303\251').sh"
  git -C "$repo" add -A && git -C "$repo" commit -qm accent
  got="$(cd "$repo" && main pull_request "$base" trunk trunk)"
  rm -rf "$repo"
  [ "$got" = "$SHELL_ONLY" ] \
    || { echo "FAIL: a non-ASCII file in scripts/ must select bash, got: $got"; exit 1; }
  echo "PASS: test_non_ascii_filename_in_an_area_selects_the_area"
}

test_a_stacked_pr_runs_everything() {
  local repo base got
  repo="$(scratch_repo)"; base="$(git -C "$repo" rev-parse HEAD)"
  printf '# more\n' >> "$repo/docs/readme.md"
  git -C "$repo" add -A && git -C "$repo" commit -qm docs
  # Based on another feature branch, not the default one: after the parent merges,
  # GitHub retargets the PR without a new run, so the filter must not narrow here.
  got="$(cd "$repo" && main pull_request "$base" feat/parent trunk)"
  rm -rf "$repo"
  [ "$got" = "$EVERYTHING" ] \
    || { echo "FAIL: a PR into a non-default branch must run everything, got: $got"; exit 1; }
  echo "PASS: test_a_stacked_pr_runs_everything"
}

test_a_pr_with_an_unknown_default_branch_runs_everything() {
  local got
  got="$(main pull_request deadbeef feat/x "")"
  [ "$got" = "$EVERYTHING" ] \
    || { echo "FAIL: an unknown default branch must fail closed, got: $got"; exit 1; }
  echo "PASS: test_a_pr_with_an_unknown_default_branch_runs_everything"
}

test_non_pr_event_runs_everything() {
  local got
  got="$(main push "")"
  [ "$got" = "$EVERYTHING" ] \
    || { echo "FAIL: push event should run everything, got: $got"; exit 1; }
  echo "PASS: test_non_pr_event_runs_everything"
}

test_pr_without_base_fails_closed() {
  local got
  got="$(main pull_request "")"
  [ "$got" = "$EVERYTHING" ] \
    || { echo "FAIL: a PR with no base sha should run everything, got: $got"; exit 1; }
  echo "PASS: test_pr_without_base_fails_closed"
}

# A run-everything path listed first, with far more paths after it than a pipe
# holds: the filter stops classifying early, and git must still exit cleanly.
test_a_large_diff_that_runs_everything_exits_zero() {
  local repo base got code=0
  repo="$(scratch_repo)"; base="$(git -C "$repo" rev-parse HEAD)"
  mkdir -p "$repo/.github/workflows" "$repo/docs/many"
  printf 'on: push\n' > "$repo/.github/workflows/ci.yml"
  for i in $(seq 1 4000); do : > "$repo/docs/many/page-with-a-long-name-$i.md"; done
  git -C "$repo" add -A && git -C "$repo" commit -qm many
  got="$(cd "$repo" && bash "$DIR/../ci/changed-areas.sh" pull_request "$base" trunk trunk)" || code=$?
  rm -rf "$repo"
  [ "$code" = 0 ] && [ "$got" = "$EVERYTHING" ] \
    || { echo "FAIL: a large diff touching .github/ must exit 0 and run everything, got exit $code: $got"; exit 1; }
  echo "PASS: test_a_large_diff_that_runs_everything_exits_zero"
}

# The scaffold job (scripts/scaffold/e2e.sh) runs on a pull request only when something it reads changed.
scaffold() { printf '%s\n' "$@" | tr '\n' '\0' | classify_changes | grep '^scaffold=' || true; }
for f in scripts/scaffold/e2e.sh scripts/scaffold/lib/repo.mjs scripts/check-deps.mjs scripts/deps/yaml.mjs schemas/deps.schema.json \
  deps.yaml config/lib/locks.sh config/lib/heavy-config.sh global.json nuget.config Directory.Build.props Directory.Build.targets \
  Directory.Packages.props tests/Directory.Build.props .editorconfig src/Sindri/.editorconfig BannedSymbols.txt CodeMetricsConfig.txt \
  AgenticWorkflow.slnx .gitignore .github/workflows/ci.yml scripts/ci/changed-areas.sh .nvmrc; do
  [ "$(scaffold "$f")" = scaffold=true ] || { echo "FAIL: $f does not run the scaffold job"; exit 1; }
done
echo "PASS: what the generators read runs the scaffold job"
for f in src/Sindri/Aw.Sindri.Core/Board/Card.cs tests/Aw.Sindri.Tests/CardTests.cs docs/readme.md scripts/install-cs.sh config/hooks/send-gate.sh; do
  [ "$(scaffold docs/a.md "$f")" = scaffold=false ] || { echo "FAIL: $f runs the scaffold job"; exit 1; }
done
echo "PASS: another change leaves the scaffold job out"

# A generated project references these, directly or through them: a new reference must not slip past the list.
root="$DIR/../.."
todo="src/Aw.Analyzers/Aw.Analyzers.csproj src/Aw.Kernel/Aw.Kernel.csproj src/Aw.Kernel.Telemetry/Aw.Kernel.Telemetry.csproj
  src/Toolkit/Aw.Sindri.Toolkit/Aw.Sindri.Toolkit.csproj tests/Aw.Kernel.Testing/Aw.Kernel.Testing.csproj
  tests/Aw.Architecture.Tests/Aw.Architecture.Tests.csproj"
seen=0
for project in $todo; do
  [ -f "$root/$project" ] || { echo "FAIL: $project is gone: correct the list in changed-areas.sh and here"; exit 1; }
done
# Aw.Architecture.Tests references every package; it runs for its own files only, since CI's .NET job runs it on every change.
todo="${todo%tests/Aw.Architecture.Tests*}"
while [ -n "${todo//[[:space:]]/}" ]; do
  read -r project rest <<<"$(echo $todo)"
  todo="$rest"
  seen=$((seen + 1))
  [ "$(scaffold "$project")" = scaffold=true ] || { echo "FAIL: $project is referenced by a generated project and does not run the scaffold job"; exit 1; }
  for ref in $(sed -n 's/.*<ProjectReference Include="\([^"]*\)".*/\1/p' "$root/$project" | tr '\\' '/'); do
    next="$(cd "$root/$(dirname "$project")/$(dirname "$ref")" && pwd)/$(basename "$ref")"
    todo="$todo ${next#"$(cd "$root" && pwd)/"}"
  done
done
[ "$seen" -ge 5 ] || { echo "FAIL: the reference walk read $seen projects"; exit 1; }
echo "PASS: every project a generated one references runs the scaffold job"
[ "$(scaffold tests/Aw.Architecture.Tests/Packages.cs)" = scaffold=true ] || { echo "FAIL: the registry the generators edit"; exit 1; }
[ "$(main push "" | grep scaffold)" = scaffold=true ] || { echo "FAIL: a push must run the scaffold job"; exit 1; }
echo "PASS: a push runs the scaffold job"

# The parts of the .NET job that a narrowed run leaves out.
part() { local key="$1"; shift; printf '%s\n' "$@" | tr '\n' '\0' | classify_changes | grep "^$key=" || true; }
parts() { # <files> <wanted aot_packages, judge_hooks, tool_suites>
  local got="" key
  # shellcheck disable=SC2086  # a list of paths
  for key in aot_packages judge_hooks tool_suites; do got="$got$(part "$key" $1 | cut -d= -f2) "; done
  [ "$got" = "$2 " ] || { echo "FAIL: $1 gives aot_packages, judge_hooks, tool_suites = $got, want $2"; exit 1; }
}
parts config/hooks/send-gate.sh " true false"
parts config/statusline.sh " true false"
parts config/lib/locks.sh " true false"
parts config/policy/hook-budgets.json " true false"
parts scripts/replay/run-hooks.sh " true false"
parts src/Hooks/Aw.Hooks.Host/Program.cs "Hooks true false"
parts config/lib/tests/sindri-cs-hook-surface.test.sh " true false"
parts config/lib/merge-hook.sh " false false"
parts src/Judge/Aw.Judge.Host/Program.cs "Judge true false"
parts src/Judge/AGENTS.md " true false"
parts src/Meta/Aw.Meta.Core/Gate/CiStanding.cs "Meta false false"
parts "src/Meta/a.cs src/Packets/b.cs src/Meta/c.cs" "Meta Packets false false"
parts src/Sindri/Aw.Sindri.Ui.AotSmoke/run.sh "Sindri false false"
parts src/Sindri/Aw.Sindri.Ui/Shell/Main.cs " false false"
parts src/Forge/Aw.Forge.Core/Pull.cs " false true"
parts scripts/cutover-clean-ts.sh " false true"
parts docs/a.md " false false"
# A package that gets a smoke must be in the list, or a change to its source runs none.
for smoke in "$DIR"/../../src/*.AotSmoke/run.sh "$DIR"/../../src/*/*.AotSmoke/run.sh "$DIR"/../../src/*/aot-smoke/run.sh; do
  package="$(cut -d/ -f1 <<<"${smoke#"$DIR/../../src/"}")"
  case "$package" in Sindri|Redaction|Aw.Kernel*) continue ;; esac   # Sindri's: the sandbox step or the night. The others: a whole run
  [ "$(part aot_packages "src/$package/a.cs")" = "aot_packages=$package" ] || { echo "FAIL: src/$package has a smoke, and a change there does not run it"; exit 1; }
done
echo "PASS: hooks, judge, smokes and the suites that build a .NET tool are named"

test_a_csharp_change_names_its_projects() {
  local repo base got
  repo="$(scratch_repo)"
  mkdir -p "$repo/src/Core" "$repo/src/Aw.Kernel" "$repo/tests/Aw.Sindri.Tests" "$repo/tests/B.Tests"
  echo '<Project/>' | tee "$repo/src/Core/Core.csproj" "$repo/src/Aw.Kernel/Aw.Kernel.csproj" > "$repo/tests/B.Tests/B.Tests.csproj"
  echo '<Project><ProjectReference Include="..\..\src\Core\Core.csproj" /></Project>' > "$repo/tests/Aw.Sindri.Tests/Aw.Sindri.Tests.csproj"
  git -C "$repo" add -A && git -C "$repo" commit -qm projects; base="$(git -C "$repo" rev-parse HEAD)"
  echo x > "$repo/src/Core/a.cs"; git -C "$repo" add -A && git -C "$repo" commit -qm core
  got="$(cd "$repo" && main pull_request "$base" trunk trunk | tail -4 | tr '\n' ' ')"
  [ "$got" = "dotnet_full=false sandbox=true projects=tests/Aw.Sindri.Tests sandbox_projects=tests/Aw.Sindri.Tests " ] || { echo "FAIL: a leaf C# change: $got"; exit 1; }
  got="$(cd "$repo" && AW_CI_FULL_SOLUTION=1 main pull_request "$base" trunk trunk)"
  [ "$got" = "$EVERYTHING" ] || { echo "FAIL: AW_CI_FULL_SOLUTION=1 must run everything: $got"; exit 1; }
  base="$(git -C "$repo" rev-parse HEAD)"
  echo x > "$repo/src/Aw.Kernel/a.cs"; git -C "$repo" add -A && git -C "$repo" commit -qm kernel
  got="$(cd "$repo" && main pull_request "$base" trunk trunk | tail -4 | tr '\n' ' ')"
  [ "$got" = "dotnet_full=true sandbox=true projects= sandbox_projects= " ] || { echo "FAIL: a kernel change: $got"; exit 1; }
  base="$(git -C "$repo" rev-parse HEAD)"
  echo '<Project/>' > "$repo/Directory.Packages.props"; git -C "$repo" add -A && git -C "$repo" commit -qm versions
  got="$(cd "$repo" && main pull_request "$base" trunk trunk | tr '\n' ' ')"
  case "$got" in
    *"judge_hooks=true tool_suites=true aot_packages= dotnet_full=true sandbox=true"*) ;;
    *) echo "FAIL: a whole-solution run must be the whole .NET job: $got"; exit 1 ;;
  esac
  if (cd "$repo" && PATH=/usr/bin:/bin CHANGED_AREAS_DIR=/nowhere main pull_request "$base" trunk trunk) > /dev/null 2>&1; then echo "FAIL: no answer about the projects must fail the step"; exit 1; fi
  rm -rf "$repo"
  echo "PASS: test_a_csharp_change_names_its_projects"
}

test_a_csharp_change_names_its_projects
test_non_pr_event_runs_everything
test_pr_without_base_fails_closed
test_a_large_diff_that_runs_everything_exits_zero
test_rename_out_of_an_area_selects_the_area
test_non_ascii_filename_in_an_area_selects_the_area
test_a_stacked_pr_runs_everything
test_a_pr_with_an_unknown_default_branch_runs_everything
