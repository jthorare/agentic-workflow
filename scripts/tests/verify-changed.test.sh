#!/usr/bin/env bash
# Tests for scripts/verify-changed.sh:
#   - usage/refusal checks and safe path/ref validation (-- before git paths, leading-dash filenames)
#   - origin/main fetch, --no-fetch, --dry-run, and offline fallback when local origin/main exists
#   - selective check routing (only affected checks run for docs, skills, tool-examples, deps, scripts, C#)
#   - R1-06: dotnet build -m:2 followed by dotnet test --project ... --no-build routed through heavy.sh --light
#            (strict MTP stub exits 5 if -m:2 is passed to dotnet test)
#   - R1-07: --json stdout completely isolated from tool stderr, with concise ANSI-stripped failure excerpts
# Bash 3.2 compatible (macOS /bin/bash). Writes nothing outside its temp directory.
set -euo pipefail

REPO="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd -P)"
SCRIPT="$REPO/scripts/verify-changed.sh"
PASS=0
FAIL=0

TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/verify-changed-test.XXXXXX")"
trap 'rm -rf "$TMPROOT"' EXIT

# Isolate HOME and AW_STATE_DIR and scrub inherited heavy env so nothing leaks from or to the caller environment.
for _v in $(compgen -e | grep -E '^AW_(HEAVY|SESSION_HEAVY)' || true); do
  unset "$_v"
done
unset _v
export HOME="$TMPROOT/home"
export AW_STATE_DIR="$TMPROOT/state"
mkdir -p "$HOME" "$AW_STATE_DIR"

ok()   { PASS=$((PASS + 1)); echo "  ok   $1"; }
fail() { FAIL=$((FAIL + 1)); echo "  FAIL $1"; }

assert_eq() {
  local label="$1" want="$2" got="$3"
  if [ "$got" = "$want" ]; then ok "$label"; else fail "$label: got '$got', want '$want'"; fi
}

assert_contains() {
  local label="$1" haystack="$2" needle="$3"
  case "$haystack" in
    *"$needle"*) ok "$label" ;;
    *) fail "$label: expected substring '$needle' in: $haystack" ;;
  esac
}

assert_not_contains() {
  local label="$1" haystack="$2" needle="$3"
  case "$haystack" in
    *"$needle"*) fail "$label: unexpected substring '$needle' in: $haystack" ;;
    *) ok "$label" ;;
  esac
}

# Create a scratch git repo cloned from a local bare origin with stubbed check tools.
# Sets SCRATCH_ORIGIN, SCRATCH_REPO, SCRATCH_CALLS, SCRATCH_BIN.
make_scratch_repo() {
  local name="$1"
  local base_dir="$TMPROOT/$name"
  SCRATCH_ORIGIN="$base_dir/origin.git"
  SCRATCH_REPO="$base_dir/repo"
  SCRATCH_CALLS="$base_dir/calls.log"
  SCRATCH_BIN="$base_dir/bin"
  mkdir -p "$base_dir" "$SCRATCH_BIN"
  : > "$SCRATCH_CALLS"

  git init --bare -b main "$SCRATCH_ORIGIN" >/dev/null 2>&1
  git clone --quiet "$SCRATCH_ORIGIN" "$SCRATCH_REPO" >/dev/null 2>&1
  git -C "$SCRATCH_REPO" config user.email "test@example.com"
  git -C "$SCRATCH_REPO" config user.name "Test User"

  mkdir -p \
    "$SCRATCH_REPO/scripts/tests" \
    "$SCRATCH_REPO/docs" \
    "$SCRATCH_REPO/skills/review" \
    "$SCRATCH_REPO/config/tool-examples" \
    "$SCRATCH_REPO/src/Core" \
    "$SCRATCH_REPO/src/Alpha" \
    "$SCRATCH_REPO/src/Beta" \
    "$SCRATCH_REPO/tests/Alpha.Tests" \
    "$SCRATCH_REPO/tests/Beta.Tests"

  # Stub heavy.sh: records invocation and executes the wrapped command.
  cat > "$SCRATCH_REPO/scripts/heavy.sh" <<EOF
#!/usr/bin/env bash
printf 'heavy:%s\n' "\$*" >> "$SCRATCH_CALLS"
if [ "\${1:-}" = "--light" ] || [ "\${1:-}" = "--expensive" ]; then shift; fi
exec "\$@"
EOF
  chmod +x "$SCRATCH_REPO/scripts/heavy.sh"

  # Stub format-touched.sh
  cat > "$SCRATCH_REPO/scripts/format-touched.sh" <<EOF
#!/usr/bin/env bash
printf 'format-touched:AW_HEAVY=%s:%s\n' "\${AW_HEAVY:-}" "\$*" >> "$SCRATCH_CALLS"
echo "format stub stderr noise" >&2
if [ "\${STUB_FORMAT_FAIL:-0}" = "1" ]; then
  echo "src/Alpha/Foo.cs(3,1): error WHITESPACE: Fix whitespace formatting." >&2
  exit 1
fi
echo "format ok: \$#"
EOF
  chmod +x "$SCRATCH_REPO/scripts/format-touched.sh"

  # Stub check-prose.sh
  cat > "$SCRATCH_REPO/scripts/check-prose.sh" <<EOF
#!/usr/bin/env bash
printf 'check-prose:%s\n' "\$*" >> "$SCRATCH_CALLS"
echo "check-prose stderr summary" >&2
if [ "\${STUB_PROSE_FAIL:-0}" = "1" ]; then
  for i in \$(seq 1 30); do echo "noise line \$i"; done
  printf '\033[31mdocs/guide.md:2:1: error Aw.Slop: robust is banned\033[0m\n' >&2
  exit 1
fi
EOF
  chmod +x "$SCRATCH_REPO/scripts/check-prose.sh"

  # Stub check-tool-examples.mjs
  cat > "$SCRATCH_REPO/scripts/check-tool-examples.mjs" <<EOF
import fs from "node:fs";
fs.appendFileSync("$SCRATCH_CALLS", "tool-examples:" + process.argv.slice(2).join(" ") + "\\n");
console.log("check-tool-examples: ok");
EOF

  # Stub check-deps.mjs
  cat > "$SCRATCH_REPO/scripts/check-deps.mjs" <<EOF
import fs from "node:fs";
fs.appendFileSync("$SCRATCH_CALLS", "deps:" + process.argv.slice(2).join(" ") + "\\n");
console.log("check-deps: ok");
EOF

  # Sample scripts and bash test suites
  cat > "$SCRATCH_REPO/scripts/foo.sh" <<'EOF'
#!/usr/bin/env bash
echo foo
EOF
  cat > "$SCRATCH_REPO/scripts/bar.sh" <<'EOF'
#!/usr/bin/env bash
echo bar
EOF
  cat > "$SCRATCH_REPO/scripts/tests/foo.test.sh" <<EOF
#!/usr/bin/env bash
printf 'bash-test:foo:SINDRI_LAUNCH=%s\n' "\${AW_SINDRI_LAUNCH:-unset}" >> "$SCRATCH_CALLS"
echo "foo suite passed"
EOF
  cat > "$SCRATCH_REPO/scripts/tests/foo-extra.test.sh" <<EOF
#!/usr/bin/env bash
printf 'bash-test:foo-extra\n' >> "$SCRATCH_CALLS"
echo "foo-extra suite passed"
EOF
  cat > "$SCRATCH_REPO/scripts/tests/bar.test.sh" <<EOF
#!/usr/bin/env bash
printf 'bash-test:bar\n' >> "$SCRATCH_CALLS"
echo "bar suite passed"
EOF
  chmod +x "$SCRATCH_REPO/scripts/foo.sh" "$SCRATCH_REPO/scripts/bar.sh" \
    "$SCRATCH_REPO/scripts/tests/foo.test.sh" "$SCRATCH_REPO/scripts/tests/foo-extra.test.sh" \
    "$SCRATCH_REPO/scripts/tests/bar.test.sh"

  # C# project graph:
  #   src/Core/Core.csproj <- src/Alpha/Alpha.csproj <- tests/Alpha.Tests/Alpha.Tests.csproj
  #   src/Beta/Beta.csproj <- tests/Beta.Tests/Beta.Tests.csproj
  cat > "$SCRATCH_REPO/src/Core/Core.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk"></Project>
EOF
  cat > "$SCRATCH_REPO/src/Core/Base.cs" <<'EOF'
namespace Core;
public static class Base { }
EOF
  cat > "$SCRATCH_REPO/src/Alpha/Alpha.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <ProjectReference Include="../Core/Core.csproj" />
  </ItemGroup>
</Project>
EOF
  cat > "$SCRATCH_REPO/src/Alpha/Foo.cs" <<'EOF'
namespace Alpha;
public static class Foo { }
EOF
  cat > "$SCRATCH_REPO/src/Beta/Beta.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk"></Project>
EOF
  cat > "$SCRATCH_REPO/src/Beta/Bar.cs" <<'EOF'
namespace Beta;
public static class Bar { }
EOF
  cat > "$SCRATCH_REPO/tests/Alpha.Tests/Alpha.Tests.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <ProjectReference Include="../../src/Alpha/Alpha.csproj" />
  </ItemGroup>
</Project>
EOF
  cat > "$SCRATCH_REPO/tests/Beta.Tests/Beta.Tests.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <ProjectReference Include="../../src/Beta/Beta.csproj" />
  </ItemGroup>
</Project>
EOF

  echo "docs" > "$SCRATCH_REPO/docs/guide.md"
  echo "skill" > "$SCRATCH_REPO/skills/review/SKILL.md"
  echo '{"examples":[]}' > "$SCRATCH_REPO/config/tool-examples/sindri-mcp.json"
  echo "packages: {}" > "$SCRATCH_REPO/deps.yaml"

  # Strict dotnet stub simulating xUnit v3 / Microsoft.Testing.Platform (R1-06):
  #   - Rejects `-m*` on `dotnet test` with exit 5!
  #   - Requires `-m:2` on `dotnet build`
  #   - Requires `--no-build` on `dotnet test`
  cat > "$SCRATCH_BIN/dotnet" <<EOF
#!/usr/bin/env bash
printf 'dotnet:%s\n' "\$*" >> "$SCRATCH_CALLS"
sub="\${1:-}"
if [ "\$sub" = "build" ]; then
  case " \$* " in
    *" -m:2 "*) ;;
    *) echo "stub dotnet build: expected -m:2" >&2; exit 9 ;;
  esac
  if [ "\${STUB_BUILD_FAIL:-0}" = "1" ]; then
    echo "src/Alpha/Foo.cs(2,10): error CS1002: ; expected" >&2
    exit 1
  fi
  echo "Build succeeded."
  exit 0
elif [ "\$sub" = "test" ]; then
  for arg in "\$@"; do
    case "\$arg" in
      -m|-m:*|-maxcpucount*)
        echo "MTP error: unrecognized option '\$arg' (exit 5)" >&2
        exit 5
        ;;
    esac
  done
  case " \$* " in
    *" --no-build "*) ;;
    *) echo "stub dotnet test: expected --no-build" >&2; exit 9 ;;
  esac
  if [ "\${STUB_TEST_FAIL:-0}" = "1" ]; then
    echo "FAILED Alpha.Tests.FooTests.Works: Assert.Equal() Failure" >&2
    exit 2
  fi
  echo "Passed! - Failed: 0, Passed: 3, Skipped: 0"
  exit 0
fi
echo "stub dotnet: unexpected subcommand \$sub" >&2
exit 9
EOF
  chmod +x "$SCRATCH_BIN/dotnet"

  git -C "$SCRATCH_REPO" add -A
  git -C "$SCRATCH_REPO" commit --quiet -m "initial"
  git -C "$SCRATCH_REPO" push --quiet -u origin main
  git -C "$SCRATCH_REPO" checkout --quiet -b feat/test
}

echo "1. usage, refusals, and safe ref/path validation"

set +e
out="$(/bin/bash "$SCRIPT" --bogus 2>&1)"; rc=$?
set -e
assert_eq "unknown option exits 2" "2" "$rc"
assert_contains "unknown option names flag" "$out" "unknown option: --bogus"

set +e
out="$(/bin/bash "$SCRIPT" --base 2>&1)"; rc=$?
set -e
assert_eq "--base without value exits 2" "2" "$rc"

set +e
out="$(/bin/bash "$SCRIPT" --base -n --no-fetch 2>&1)"; rc=$?
set -e
assert_eq "--base starting with dash rejected (exit 2)" "2" "$rc"
assert_contains "--base dash error message" "$out" "unsafe or invalid --base ref"

set +e
out="$(/bin/bash "$SCRIPT" --base "main..HEAD" --no-fetch 2>&1)"; rc=$?
set -e
assert_eq "--base containing range syntax rejected (exit 2)" "2" "$rc"

mkdir -p "$TMPROOT/not-a-repo"
set +e
out="$(/bin/bash "$SCRIPT" --root "$TMPROOT/not-a-repo" --no-fetch 2>&1)"; rc=$?
set -e
assert_eq "--root outside git repo exits 2" "2" "$rc"

make_scratch_repo "leading-dash"
echo "leading dash prose" > "$SCRATCH_REPO/docs/-weird.md"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json 2>"$TMPROOT/dash.err")"; rc=$?
set -e
assert_eq "leading-dash markdown file succeeds safely" "0" "$rc"
assert_eq "leading-dash stderr empty in --json mode" "" "$(cat "$TMPROOT/dash.err")"
assert_contains "check-prose received -- before leading-dash path" "$(cat "$SCRATCH_CALLS")" "check-prose:--base "
assert_contains "check-prose received -- docs/-weird.md" "$(cat "$SCRATCH_CALLS")" "-- docs/-weird.md"

echo "2. fetch origin/main, --no-fetch, --dry-run, and offline fallback"

make_scratch_repo "fetch-test"
# Advance origin/main from a second clone so SCRATCH_REPO is behind origin/main.
SECOND="$TMPROOT/fetch-test/second"
git clone --quiet "$SCRATCH_ORIGIN" "$SECOND" >/dev/null 2>&1
git -C "$SECOND" config user.email "other@example.com"
git -C "$SECOND" config user.name "Other"
echo "upstream change" >> "$SECOND/deps.yaml"
git -C "$SECOND" commit --quiet -am "upstream deps update"
git -C "$SECOND" push --quiet origin main
upstream_sha="$(git -C "$SECOND" rev-parse HEAD)"

# Make a local docs-only change on feat/test.
echo "local doc edit" >> "$SCRATCH_REPO/docs/guide.md"
git -C "$SCRATCH_REPO" commit --quiet -am "doc edit"

# --dry-run skips fetch and executes nothing.
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --dry-run --json 2>"$TMPROOT/dry.err")"; rc=$?
set -e
assert_eq "--dry-run --json exits 0" "0" "$rc"
assert_eq "--dry-run --json stderr empty" "" "$(cat "$TMPROOT/dry.err")"
assert_eq "--dry-run sets dryRun=true" "true" "$(printf '%s' "$out" | jq -r '.dryRun')"
assert_eq "--dry-run skips fetch" "dry-run" "$(printf '%s' "$out" | jq -r '.fetch.skippedReason')"
assert_eq "--dry-run planned status" "planned" "$(printf '%s' "$out" | jq -r '.checks[0].status')"
assert_eq "--dry-run executes zero stub tools" "" "$(cat "$SCRATCH_CALLS")"

# Real run fetches origin/main first!
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --json 2>"$TMPROOT/fetch.err")"; rc=$?
set -e
assert_eq "default run fetches origin/main and exits 0" "0" "$rc"
assert_eq "fetch.attempted is true" "true" "$(printf '%s' "$out" | jq -r '.fetch.attempted')"
assert_eq "fetch.ok is true" "true" "$(printf '%s' "$out" | jq -r '.fetch.ok')"
assert_eq "origin/main ref was updated by fetch" "$upstream_sha" "$(git -C "$SCRATCH_REPO" rev-parse origin/main)"
assert_eq "only prose ran (upstream deps.yaml not falsely flagged)" "1" "$(printf '%s' "$out" | jq -r '.summary.total')"
assert_eq "check kind is prose" "prose" "$(printf '%s' "$out" | jq -r '.checks[0].kind')"

# Offline fallback when origin URL is broken but local origin/main exists.
git -C "$SCRATCH_REPO" remote set-url origin "/nonexistent/origin.git"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --json 2>"$TMPROOT/offline.err")"; rc=$?
set -e
assert_eq "broken fetch falls back to local origin/main and exits 0" "0" "$rc"
assert_eq "offline fetch.ok is false" "false" "$(printf '%s' "$out" | jq -r '.fetch.ok')"
assert_eq "offline stderr stays empty in --json mode" "" "$(cat "$TMPROOT/offline.err")"
assert_contains "offline fetch.warning recorded in JSON" "$(printf '%s' "$out" | jq -r '.fetch.warning')" "nonexistent"
rc=0
/bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --report-only >"$TMPROOT/offline.json" 2>/dev/null || rc=$?
assert_eq "report-only refuses a stale base after a failed fetch" "2" "$rc"
assert_eq "a stale base produces no gate input" "" "$(cat "$TMPROOT/offline.json")"

echo "3. selective routing: skills, tool-examples, deps, and affected bash-tests"

make_scratch_repo "routing-skills"
echo "updated skill" >> "$SCRATCH_REPO/skills/review/SKILL.md"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json)"; rc=$?
set -e
assert_eq "skill change exits 0" "0" "$rc"
kinds="$(printf '%s' "$out" | jq -r '[.checks[].kind] | join(",")')"
assert_eq "skill change runs prose and tool-examples only" "prose,tool-examples" "$kinds"

make_scratch_repo "routing-deps"
echo "# comment" >> "$SCRATCH_REPO/deps.yaml"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json)"; rc=$?
set -e
assert_eq "deps.yaml change exits 0" "0" "$rc"
kinds="$(printf '%s' "$out" | jq -r '[.checks[].kind] | join(",")')"
assert_eq "deps.yaml change runs deps only" "deps" "$kinds"

make_scratch_repo "routing-bash"
echo "# tweak" >> "$SCRATCH_REPO/scripts/foo.sh"
set +e
out="$(AW_SINDRI_LAUNCH="LCH-leak-check" PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json)"; rc=$?
set -e
assert_eq "script change exits 0" "0" "$rc"
targets="$(printf '%s' "$out" | jq -r '[.checks[].target] | join(",")')"
assert_eq "only foo.test.sh and foo-extra.test.sh run (not bar.test.sh)" \
  "scripts/tests/foo-extra.test.sh,scripts/tests/foo.test.sh" "$targets"
assert_contains "bash-tests sandbox strips AW_SINDRI_LAUNCH" "$(cat "$SCRATCH_CALLS")" "bash-test:foo:SINDRI_LAUNCH=unset"
assert_not_contains "unrelated bar.test.sh did not run" "$(cat "$SCRATCH_CALLS")" "bash-test:bar"

echo "4. R1-06: C# selective routing + dotnet build -m:2 then dotnet test --no-build via heavy.sh --light"

make_scratch_repo "routing-csharp"
# Edit Core/Base.cs -> transitively reaches Alpha.Tests, NOT Beta.Tests!
echo "// edit" >> "$SCRATCH_REPO/src/Core/Base.cs"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json 2>"$TMPROOT/cs.err")"; rc=$?
set -e
assert_eq "C# change exits 0 with strict MTP stub" "0" "$rc"
assert_eq "C# --json stderr empty" "" "$(cat "$TMPROOT/cs.err")"
kinds="$(printf '%s' "$out" | jq -r '[.checks[].kind] | join(",")')"
assert_eq "C# change runs dotnet-format and dotnet-test only" "dotnet-format,dotnet-test" "$kinds"
assert_eq "only transitive Alpha.Tests selected (not Beta.Tests)" \
  "tests/Alpha.Tests" "$(printf '%s' "$out" | jq -r '.checks[1].target')"

calls="$(cat "$SCRATCH_CALLS")"
assert_contains "dotnet build runs through heavy.sh --light with -m:2" "$calls" \
  "heavy:--light dotnet build tests/Alpha.Tests -m:2 -warnaserror"
assert_contains "dotnet test runs through heavy.sh --light with --no-build and no -m:2" "$calls" \
  "heavy:--light dotnet test --project tests/Alpha.Tests --no-build --filter-not-trait Lane=heavy --ignore-exit-code 8"
assert_not_contains "Beta.Tests was not built or tested" "$calls" "Beta.Tests"

# Build failure short-circuits dotnet test --no-build and sets phaseFailed="build".
: > "$SCRATCH_CALLS"
set +e
out="$(STUB_BUILD_FAIL=1 PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json 2>"$TMPROOT/cs-bfail.err")"; rc=$?
set -e
assert_eq "build failure exits 1" "1" "$rc"
assert_eq "build failure --json stderr empty" "" "$(cat "$TMPROOT/cs-bfail.err")"
assert_eq "build failure phaseFailed is build" "build" "$(printf '%s' "$out" | jq -r '.checks[1].phaseFailed')"
assert_contains "build failure excerpt includes compiler error" "$(printf '%s' "$out" | jq -r '.checks[1].excerpt')" "CS1002"
assert_not_contains "dotnet test skipped after build failure" "$(cat "$SCRATCH_CALLS")" "dotnet:test "

# Test failure after passing build sets phaseFailed="test" and captures test excerpt.
: > "$SCRATCH_CALLS"
set +e
out="$(STUB_TEST_FAIL=1 PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json 2>"$TMPROOT/cs-tfail.err")"; rc=$?
set -e
assert_eq "test failure exits 1" "1" "$rc"
assert_eq "test failure phaseFailed is test" "test" "$(printf '%s' "$out" | jq -r '.checks[1].phaseFailed')"
assert_contains "test failure excerpt includes Assert failure" "$(printf '%s' "$out" | jq -r '.checks[1].excerpt')" "Assert.Equal() Failure"

# Deleted .cs file still triggers dotnet-test without breaking format-touched.
make_scratch_repo "deleted-cs"
git -C "$SCRATCH_REPO" rm --quiet src/Alpha/Foo.cs
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json)"; rc=$?
set -e
assert_eq "deleted .cs exits 0" "0" "$rc"
kinds="$(printf '%s' "$out" | jq -r '[.checks[].kind] | join(",")')"
assert_eq "deleted .cs skips dotnet-format and runs dotnet-test" "dotnet-test" "$kinds"

# .csproj edit triggers BOTH deps and dotnet-test.
make_scratch_repo "csproj-edit"
echo "<!-- edit -->" >> "$SCRATCH_REPO/src/Alpha/Alpha.csproj"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json)"; rc=$?
set -e
assert_eq ".csproj edit exits 0" "0" "$rc"
kinds="$(printf '%s' "$out" | jq -r '[.checks[].kind] | join(",")')"
assert_eq ".csproj edit runs deps and dotnet-test" "deps,dotnet-test" "$kinds"

echo "5. R1-07: --json stdout isolation and concise ANSI-stripped failure excerpts"

make_scratch_repo "json-isolation"
echo "robust text" >> "$SCRATCH_REPO/docs/guide.md"
set +e
STUB_PROSE_FAIL=1 PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json \
  >"$TMPROOT/iso.out" 2>"$TMPROOT/iso.err"
rc=$?
set -e
assert_eq "failing check exits 1" "1" "$rc"
assert_eq "--json stderr is completely empty even when tool writes to stderr" "" "$(cat "$TMPROOT/iso.err")"
if jq -e . "$TMPROOT/iso.out" >/dev/null 2>&1; then
  ok "--json stdout is pure valid JSON"
else
  fail "--json stdout is not valid JSON: $(cat "$TMPROOT/iso.out")"
fi
assert_eq "JSON ok is false" "false" "$(jq -r '.ok' "$TMPROOT/iso.out")"
assert_eq "JSON summary.failed is 1" "1" "$(jq -r '.summary.failed' "$TMPROOT/iso.out")"
excerpt="$(jq -r '.checks[0].excerpt' "$TMPROOT/iso.out")"
assert_contains "JSON excerpt includes error line" "$excerpt" "error Aw.Slop: robust is banned"
esc_char="$(printf '\033')"
assert_not_contains "JSON excerpt strips ANSI escapes" "$excerpt" "$esc_char"
excerpt_len="${#excerpt}"
if [ "$excerpt_len" -gt 0 ] && [ "$excerpt_len" -le 2100 ]; then
  ok "JSON excerpt is concisely bounded (${excerpt_len} chars)"
else
  fail "JSON excerpt length out of bounds: ${excerpt_len}"
fi

# The workflow must distinguish completed red checks from a broken verifier.
metrics="$TMPROOT/roi logs/metrics.jsonl"
report_args=(--root "$SCRATCH_REPO" --no-fetch --json --report-only --roi-log "$metrics")
rc=0
STUB_PROSE_FAIL=1 PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" "${report_args[@]}" >"$TMPROOT/red.json" || rc=$?
assert_eq "report-only returns a completed red check" "0" "$rc"
assert_eq "the gate sees passed=false" "false" "$(jq -r '.passed' "$TMPROOT/red.json")"
assert_eq "the gate gets the bounded excerpt" "$excerpt" "$(jq -r '.checks[0].errorTail' "$TMPROOT/red.json")"
log_path="$(jq -r '.checks[0].logPath' "$TMPROOT/red.json")"
assert_contains "the failure log survives cleanup" "$(cat "$log_path")" "error Aw.Slop"
rc=0
PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" "${report_args[@]}" >"$TMPROOT/green.json" || rc=$?
assert_eq "report-only returns a completed green check" "0" "$rc"
assert_eq "the gate sees passed=true" "true" "$(jq -r '.passed' "$TMPROOT/green.json")"
rc=0
PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" "${report_args[@]}" --base ..bad >"$TMPROOT/bad.json" 2>/dev/null || rc=$?
assert_eq "report-only keeps preflight errors separate" "2" "$rc"
assert_eq "preflight errors emit no check report" "" "$(cat "$TMPROOT/bad.json")"
rc=0
/bin/bash "$SCRIPT" "${report_args[@]}" --dry-run >"$TMPROOT/plan.json" 2>/dev/null || rc=$?
assert_eq "a dry run cannot certify checks" "2" "$rc"
assert_eq "a dry run produces no gate input" "" "$(cat "$TMPROOT/plan.json")"

# The stock command pins cwd and invokes the toolkit by absolute path.
mkdir -p "$TMPROOT/broken-checkout" "$SCRATCH_REPO/scripts/ci"
cp "$REPO/scripts/ci/affected-tests.sh" "$REPO/scripts/ci/affected-projects.mjs" "$SCRATCH_REPO/scripts/ci/"
cp "$SCRIPT" "$SCRATCH_REPO/scripts/verify-changed.sh"
rc=0
(cd "$TMPROOT/broken-checkout" && /bin/bash "$SCRATCH_REPO/scripts/verify-changed.sh" --base HEAD --json --report-only --roi-log "$metrics") \
  >"$TMPROOT/broken.json" 2>"$TMPROOT/broken.err" || rc=$?
assert_eq "report-only never substitutes the toolkit for a missing checkout" "2" "$rc"
assert_contains "the checkout error identifies the problem" "$(cat "$TMPROOT/broken.err")" "git repo"
assert_eq "a broken checkout produces no gate input" "" "$(cat "$TMPROOT/broken.json")"

rc=0
/bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --report-only --roi-log "$TMPROOT" \
  >"$TMPROOT/append.json" 2>"$TMPROOT/append.err" || rc=$?
assert_eq "a metrics append to a directory is a tool failure" "2" "$rc"
assert_eq "a failed metrics append produces no gate input" "" "$(cat "$TMPROOT/append.json")"

printf '%s\n' 'echo "Vale is missing" >&2' 'exit 2' > "$SCRATCH_REPO/scripts/check-prose.sh"
rc=0
/bin/bash "$SCRIPT" "${report_args[@]}" >"$TMPROOT/setup.json" 2>"$TMPROOT/setup.err" || rc=$?
assert_eq "checker setup errors take the command failure branch" "2" "$rc"
assert_contains "the tool notification includes the checker error" "$(cat "$TMPROOT/setup.err")" "Vale is missing"
assert_eq "checker setup errors produce no gate input" "" "$(cat "$TMPROOT/setup.json")"
rc=0
/bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json >"$TMPROOT/ordinary.json" || rc=$?
assert_eq "ordinary JSON retains its failed check exit" "1" "$rc"
assert_eq "ordinary JSON retains the checker exit code" "2" "$(jq -r '.checks[0].exitCode' "$TMPROOT/ordinary.json")"
rm "$SCRATCH_REPO/scripts/check-prose.sh"
rc=0
/bin/bash "$SCRIPT" "${report_args[@]}" >"$TMPROOT/missing.json" 2>"$TMPROOT/missing.err" || rc=$?
assert_eq "a missing checker takes the command failure branch" "2" "$rc"
assert_contains "the missing checker is named" "$(cat "$TMPROOT/missing.err")" "check-prose.sh not found"
assert_eq "a missing checker produces no gate input" "" "$(cat "$TMPROOT/missing.json")"
assert_eq "one metric per completed run" "[false,true]" "$(jq -sc 'map(.passed)' "$metrics")"
assert_not_contains "metrics omit tool output" "$(cat "$metrics")" "Aw.Slop"

make_scratch_repo "report-launch"
echo "# changed" >> "$SCRATCH_REPO/deps.yaml"
# only the check can't start: the choice of test projects runs on node too
printf '%s\n' '#!/bin/bash' 'case "$1" in */check-deps.mjs|check-deps.mjs) exit 127 ;; esac' "exec '$(command -v node)' \"\$@\"" > "$SCRATCH_BIN/node"
chmod +x "$SCRATCH_BIN/node"
rc=0
PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --report-only \
  >"$TMPROOT/launch.json" 2>"$TMPROOT/launch.err" || rc=$?
assert_eq "a launch failure takes the command failure branch" "2" "$rc"
assert_contains "the failed launch names the check" "$(cat "$TMPROOT/launch.err")" "deps could not run"
assert_eq "a launch failure produces no gate input" "" "$(cat "$TMPROOT/launch.json")"

# Only a completed suite has a status. The checkout and toolkit have no runner initially.
make_scratch_repo "report-runner"
report_tools="$TMPROOT/report-tools"
mkdir -p "$report_tools/ci"
cp "$SCRIPT" "$report_tools/verify-changed.sh"
cp "$REPO/scripts/ci/affected-tests.sh" "$REPO/scripts/ci/affected-projects.mjs" "$report_tools/ci/"
echo 'exit 2' > "$SCRATCH_REPO/scripts/tests/example.test.sh"
runner_args=(--root "$SCRATCH_REPO" --no-fetch --json --report-only)
for mode in missing crashed no-result bad-result sandbox; do
  if [ "$mode" != missing ]; then
    cat > "$report_tools/ci/bash-tests.sh" <<'EOF'
[ "$1" = --run-one ] || exit 0
[ "$RUNNER_CASE" = sandbox ] || echo "$4/removed" > "$4/$5.sandbox"
case "$RUNNER_CASE" in
  crashed) echo 0 > "$4/$5.rc"; exit 1 ;;
  no-result) exit 0 ;;
  bad-result) echo broken > "$4/$5.rc" ;;
  sandbox) echo 2 > "$4/$5.rc"; echo "cannot create sandbox" > "$4/$5.log" ;;
esac
EOF
  fi
  rc=0
  RUNNER_CASE="$mode" /bin/bash "$report_tools/verify-changed.sh" "${runner_args[@]}" \
    >"$TMPROOT/runner.json" 2>"$TMPROOT/runner.err" || rc=$?
  assert_eq "$mode runner is a tool error" 2 "$rc"
  assert_eq "$mode runner emits no gate input" "" "$(cat "$TMPROOT/runner.json")"
  assert_contains "$mode runner names the problem" "$(cat "$TMPROOT/runner.err")" "bash-tests"
done
rc=0
/bin/bash "$SCRIPT" "${runner_args[@]}" --roi-log "$metrics" > "$TMPROOT/suite.json" || rc=$?
assert_eq "a completed suite can return 2" 0 "$rc"
assert_eq "a completed suite failure reaches the invariant" false "$(jq -r .passed "$TMPROOT/suite.json")"

# No test project can mask the formatter's exit.
make_scratch_repo "report-format"
mkdir -p "$SCRATCH_REPO/standalone"
echo '<Project Sdk="Microsoft.NET.Sdk"></Project>' > "$SCRATCH_REPO/standalone/Only.csproj"
echo 'class Only {}' > "$SCRATCH_REPO/standalone/Only.cs"
git -C "$SCRATCH_REPO" add standalone
git -C "$SCRATCH_REPO" commit -qm "standalone formatter fixture"
echo "// edit" >> "$SCRATCH_REPO/standalone/Only.cs"
cat > "$SCRATCH_BIN/format-heavy" <<'EOF'
#!/usr/bin/env bash
echo "formatter exit $FORMAT_EXIT" >&2
exit "$FORMAT_EXIT"
EOF
chmod +x "$SCRATCH_BIN/format-heavy"
for code in 75 124 127 2; do
  rc=0
  FORMAT_EXIT="$code" AW_HEAVY="$SCRATCH_BIN/format-heavy" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" \
    --base HEAD --no-fetch --json --report-only --roi-log "$metrics" >"$TMPROOT/format.json" 2>"$TMPROOT/format.err" || rc=$?
  if [ "$code" = 2 ]; then
    assert_eq "format findings return a report" 0 "$rc"
    assert_eq "format findings reach the invariant" false "$(jq -r .passed "$TMPROOT/format.json")"
  else
    assert_eq "formatter tool exit $code fails the command" 2 "$rc"
    assert_eq "formatter tool exit $code emits no gate input" "" "$(cat "$TMPROOT/format.json")"
    assert_contains "formatter tool exit $code preserves its diagnostic" "$(cat "$TMPROOT/format.err")" "formatter exit $code"
  fi
done

echo "6. guards, regressions, delegation, precedence, interrupts, and FD=3"

# Guard 1: validate_repo_path refuses unsafe changed path (literal tab character) with exit 2.
make_scratch_repo "guard-unsafe-path"
tab_char="$(printf '\t')"
echo "bad path" > "$SCRATCH_REPO/docs/bad${tab_char}name.md"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json 2>&1)"; rc=$?
set -e
assert_eq "unsafe tab path exits 2" "2" "$rc"
assert_contains "unsafe tab path error message" "$out" "refusing unsafe changed path"

# Guard 2: nonexistent and non-executable AW_HEAVY overrides exit 2.
make_scratch_repo "guard-aw-heavy"
echo "doc" >> "$SCRATCH_REPO/docs/guide.md"
set +e
out="$(AW_HEAVY="$TMPROOT/no-such-heavy" PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json 2>&1)"; rc=$?
set -e
assert_eq "nonexistent AW_HEAVY exits 2" "2" "$rc"
assert_contains "nonexistent AW_HEAVY error message" "$out" "AW_HEAVY does not exist"

nonexec_heavy="$TMPROOT/nonexec-heavy"
echo '#!/usr/bin/env bash' > "$nonexec_heavy"
chmod -x "$nonexec_heavy"
set +e
out="$(AW_HEAVY="$nonexec_heavy" PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json 2>&1)"; rc=$?
set -e
assert_eq "non-executable AW_HEAVY exits 2" "2" "$rc"
assert_contains "non-executable AW_HEAVY error message" "$out" "not executable"

# Guard 3: spikes/* excluded from dotnet-format, deps, and dotnet-test.
make_scratch_repo "guard-spikes"
mkdir -p "$SCRATCH_REPO/spikes/demo"
echo '<Project Sdk="Microsoft.NET.Sdk"></Project>' > "$SCRATCH_REPO/spikes/demo/Demo.csproj"
echo 'namespace Demo; public class Program {}' > "$SCRATCH_REPO/spikes/demo/Program.cs"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json)"; rc=$?
set -e
assert_eq "spikes-only change exits 0" "0" "$rc"
assert_eq "spikes-only change triggers zero checks" "0" "$(printf '%s' "$out" | jq -r '.summary.total')"

# Guard 4: repo-wide trigger (Directory.Build.props) selects both Alpha.Tests and Beta.Tests.
make_scratch_repo "guard-dotnet-all"
echo '<Project></Project>' > "$SCRATCH_REPO/Directory.Build.props"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --dry-run --json)"; rc=$?
set -e
assert_eq "Directory.Build.props exits 0" "0" "$rc"
targets="$(printf '%s' "$out" | jq -r '[.checks[] | select(.kind=="dotnet-test") | .target] | join(",")')"
assert_eq "Directory.Build.props selects all test projects" "tests/Alpha.Tests,tests/Beta.Tests" "$targets"

# Parity with affected-tests.sh: non-.cs file under tests/ with no ancestor .csproj triggers all test projects.
make_scratch_repo "parity-tests-shared"
mkdir -p "$SCRATCH_REPO/tests/SharedData"
echo '{}' > "$SCRATCH_REPO/tests/SharedData/fixture.json"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --dry-run --json)"; rc=$?
set -e
assert_eq "tests/SharedData/fixture.json exits 0" "0" "$rc"
targets="$(printf '%s' "$out" | jq -r '[.checks[] | select(.kind=="dotnet-test") | .target] | join(",")')"
assert_eq "tests/SharedData/fixture.json selects all test projects" "tests/Alpha.Tests,tests/Beta.Tests" "$targets"

# Regression: linked external asset outside src/ and tests/ selects dependent test project.
make_scratch_repo "linked-external-asset"
mkdir -p "$SCRATCH_REPO/config/launcher"
echo '{"builtins":[]}' > "$SCRATCH_REPO/config/launcher/builtins.json"
cat > "$SCRATCH_REPO/src/Alpha/Alpha.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <ProjectReference Include="../Core/Core.csproj" />
    <EmbeddedResource Include="../../config/launcher/builtins.json" />
  </ItemGroup>
</Project>
EOF
git -C "$SCRATCH_REPO" add -A
git -C "$SCRATCH_REPO" commit --quiet -m "embed builtins.json"
echo '{"builtins":["x"]}' > "$SCRATCH_REPO/config/launcher/builtins.json"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --base HEAD --no-fetch --dry-run --json)"; rc=$?
set -e
assert_eq "linked external asset exits 0" "0" "$rc"
targets="$(printf '%s' "$out" | jq -r '[.checks[] | select(.kind=="dotnet-test") | .target] | join(",")')"
assert_eq "config/launcher/builtins.json selects only Alpha.Tests" "tests/Alpha.Tests" "$targets"

# Regression: wildcard filename prefix link (item-*.json) matches item-default.json, not other.json.
make_scratch_repo "linked-prefix-glob"
mkdir -p "$SCRATCH_REPO/tests/Alpha.Tests/Golden"
echo '{}' > "$SCRATCH_REPO/tests/Alpha.Tests/Golden/item-default.json"
echo '{}' > "$SCRATCH_REPO/tests/Alpha.Tests/Golden/other.json"
cat > "$SCRATCH_REPO/tests/Beta.Tests/Beta.Tests.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <ProjectReference Include="../../src/Beta/Beta.csproj" />
    <None Include="../Alpha.Tests/Golden/item-*.json" />
  </ItemGroup>
</Project>
EOF
git -C "$SCRATCH_REPO" add -A
git -C "$SCRATCH_REPO" commit --quiet -m "add prefix glob link"
echo '{"changed":1}' > "$SCRATCH_REPO/tests/Alpha.Tests/Golden/item-default.json"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --base HEAD --no-fetch --dry-run --json)"; rc=$?
set -e
assert_eq "prefix glob match exits 0" "0" "$rc"
targets="$(printf '%s' "$out" | jq -r '[.checks[] | select(.kind=="dotnet-test") | .target] | join(",")')"
assert_eq "item-default.json selects both Alpha.Tests and Beta.Tests" "tests/Alpha.Tests,tests/Beta.Tests" "$targets"

git -C "$SCRATCH_REPO" checkout --quiet -- tests/Alpha.Tests/Golden/item-default.json
echo '{"changed":1}' > "$SCRATCH_REPO/tests/Alpha.Tests/Golden/other.json"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --base HEAD --no-fetch --dry-run --json)"; rc=$?
set -e
targets="$(printf '%s' "$out" | jq -r '[.checks[] | select(.kind=="dotnet-test") | .target] | join(",")')"
assert_eq "other.json does not select Beta.Tests" "tests/Alpha.Tests" "$targets"

# Regression: $AW_STATE_DIR/bin-r1b/heavy takes precedence over $SCRATCH_REPO/scripts/heavy.sh.
make_scratch_repo "heavy-precedence"
prec_state="$TMPROOT/prec-state"
mkdir -p "$prec_state/bin-r1b"
cat > "$prec_state/bin-r1b/heavy" <<EOF
#!/usr/bin/env bash
printf 'installed-hv:%s\n' "\$*" >> "$SCRATCH_CALLS"
if [ "\${1:-}" = "--light" ] || [ "\${1:-}" = "--expensive" ]; then shift; fi
exec "\$@"
EOF
chmod +x "$prec_state/bin-r1b/heavy"
echo "// edit" >> "$SCRATCH_REPO/src/Alpha/Foo.cs"
set +e
out="$(AW_STATE_DIR="$prec_state" PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json)"; rc=$?
set -e
assert_eq "heavy precedence run exits 0" "0" "$rc"
calls="$(cat "$SCRATCH_CALLS")"
assert_contains "bin-r1b/heavy ran for dotnet-test" "$calls" "installed-hv:--light dotnet build tests/Alpha.Tests"
assert_contains "bin-r1b/heavy passed as AW_HEAVY to format-touched.sh" "$calls" "format-touched:AW_HEAVY=$prec_state/bin-r1b/heavy:"
assert_not_contains "repo scripts/heavy.sh did not run when bin-r1b/heavy exists" "$calls" "heavy:--light"

# Regression: AW_HEAVY_STATUS_FD=3 surfaces lock-wait notices live on stderr in text mode, silent in --json mode.
make_scratch_repo "heavy-status-fd"
fd_state="$TMPROOT/fd-state"
mkdir -p "$fd_state/bin-r1b"
cat > "$fd_state/bin-r1b/heavy" <<'EOF'
#!/usr/bin/env bash
if [ -n "${AW_HEAVY_STATUS_FD:-}" ]; then
  eval "echo 'heavy: waiting for the light lock (stub)' >&${AW_HEAVY_STATUS_FD}"
fi
if [ "${1:-}" = "--light" ] || [ "${1:-}" = "--expensive" ]; then shift; fi
exec "$@"
EOF
chmod +x "$fd_state/bin-r1b/heavy"
echo "// edit" >> "$SCRATCH_REPO/src/Alpha/Foo.cs"
set +e
AW_STATE_DIR="$fd_state" PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch \
  >"$TMPROOT/fd-text.out" 2>"$TMPROOT/fd-text.err"; rc=$?
set -e
assert_eq "status-fd text mode exits 0" "0" "$rc"
assert_contains "status-fd text mode shows wait notice on stderr" "$(cat "$TMPROOT/fd-text.err")" "heavy: waiting for the light lock (stub)"

set +e
AW_STATE_DIR="$fd_state" PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json \
  >"$TMPROOT/fd-json.out" 2>"$TMPROOT/fd-json.err"; rc=$?
set -e
assert_eq "status-fd json mode exits 0" "0" "$rc"
assert_eq "status-fd json mode stderr empty" "" "$(cat "$TMPROOT/fd-json.err")"
if jq -e '.ok == true' "$TMPROOT/fd-json.out" >/dev/null 2>&1; then
  ok "status-fd json mode stdout valid"
else
  fail "status-fd json mode stdout invalid: $(cat "$TMPROOT/fd-json.out")"
fi

# Regression: exit 130 from format-touched.sh aborts immediately without running check-prose.sh.
make_scratch_repo "interrupt-130"
cat > "$SCRATCH_REPO/scripts/format-touched.sh" <<EOF
#!/usr/bin/env bash
printf 'format-interrupted\n' >> "$SCRATCH_CALLS"
exit 130
EOF
chmod +x "$SCRATCH_REPO/scripts/format-touched.sh"
echo "// edit" >> "$SCRATCH_REPO/src/Alpha/Foo.cs"
echo "doc edit" >> "$SCRATCH_REPO/docs/guide.md"
set +e
PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json \
  >"$TMPROOT/int130.out" 2>"$TMPROOT/int130.err"; rc=$?
set -e
assert_eq "child exit 130 propagates as 130" "130" "$rc"
assert_contains "child exit 130 prints interrupted message" "$(cat "$TMPROOT/int130.err")" "verify-changed: interrupted"
assert_not_contains "check-prose did not run after exit 130" "$(cat "$SCRATCH_CALLS")" "check-prose:"

# Regression: direct SIGTERM stops active child immediately, exits 143, and skips check-prose.sh.
make_scratch_repo "interrupt-term"
term_pid_file="$TMPROOT/term-child.pid"
cat > "$SCRATCH_REPO/scripts/format-touched.sh" <<EOF
#!/usr/bin/env bash
echo "\$\$" > "$term_pid_file"
sleep 30
EOF
chmod +x "$SCRATCH_REPO/scripts/format-touched.sh"
echo "// edit" >> "$SCRATCH_REPO/src/Alpha/Foo.cs"
echo "doc edit" >> "$SCRATCH_REPO/docs/guide.md"
PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch \
  >"$TMPROOT/term.out" 2>"$TMPROOT/term.err" &
vc_pid=$!
for _i in $(seq 1 60); do
  [ -s "$term_pid_file" ] && break
  sleep 0.05
done
child_pid="$(cat "$term_pid_file" 2>/dev/null || true)"
if [ -n "$child_pid" ]; then
  ok "SIGTERM test observed active child pid"
else
  fail "SIGTERM test child never started"
fi
kill -TERM "$vc_pid" 2>/dev/null || true
set +e
wait "$vc_pid"; term_rc=$?
set -e
assert_eq "direct SIGTERM exits 143" "143" "$term_rc"
assert_contains "direct SIGTERM prints interrupted message" "$(cat "$TMPROOT/term.err")" "verify-changed: interrupted"
if [ -n "$child_pid" ] && kill -0 "$child_pid" 2>/dev/null; then
  kill -KILL "$child_pid" 2>/dev/null || true
  fail "direct SIGTERM left active child alive"
else
  ok "direct SIGTERM stopped active child"
fi
assert_not_contains "check-prose did not run after SIGTERM" "$(cat "$SCRATCH_CALLS")" "check-prose:"

# Regression: missing scripts/check-prose.sh in --root fails cleanly instead of falling back to toolkit root.
make_scratch_repo "missing-prose"
rm -f "$SCRATCH_REPO/scripts/check-prose.sh"
git -C "$SCRATCH_REPO" add -A
git -C "$SCRATCH_REPO" commit --quiet -m "remove check-prose"
echo "doc edit" >> "$SCRATCH_REPO/docs/guide.md"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json)"; rc=$?
set -e
assert_eq "missing check-prose in --root exits 1" "1" "$rc"
assert_eq "missing check-prose check exitCode is 2" "2" "$(printf '%s' "$out" | jq -r '.checks[0].exitCode')"
want_root="$(cd "$SCRATCH_REPO" && pwd -P)"
assert_contains "missing check-prose names target root" "$(printf '%s' "$out" | jq -r '.checks[0].excerpt')" "not found in $want_root"

# Regression: bash-tests.sh --run-one delegation enforces TMPDIR leak, HOME write, and EXCLUDED list.
make_scratch_repo "bash-delegation"
cat > "$SCRATCH_REPO/scripts/tests/foo.test.sh" <<'EOF'
#!/usr/bin/env bash
touch "$TMPDIR/stray-file"
exit 0
EOF
cat > "$SCRATCH_REPO/scripts/tests/foo-extra.test.sh" <<'EOF'
#!/usr/bin/env bash
touch "$HOME/stray-home-file"
exit 0
EOF
chmod +x "$SCRATCH_REPO/scripts/tests/foo.test.sh" "$SCRATCH_REPO/scripts/tests/foo-extra.test.sh"
echo "# tweak" >> "$SCRATCH_REPO/scripts/foo.sh"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json)"; rc=$?
set -e
assert_eq "bash-tests leaks fail verify-changed (exit 1)" "1" "$rc"
assert_contains "TMPDIR leak reported" "$(printf '%s' "$out" | jq -r '.checks[] | select(.target=="scripts/tests/foo.test.sh") | .excerpt')" "left in TMPDIR: stray-file"
assert_contains "HOME write leak reported" "$(printf '%s' "$out" | jq -r '.checks[] | select(.target=="scripts/tests/foo-extra.test.sh") | .excerpt')" "wrote into HOME or the state dir"

make_scratch_repo "bash-excluded"
cat > "$SCRATCH_REPO/scripts/tests/lane-cap-sindri.test.sh" <<'EOF'
#!/usr/bin/env bash
echo "should not run" >&2
exit 1
EOF
chmod +x "$SCRATCH_REPO/scripts/tests/lane-cap-sindri.test.sh"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json)"; rc=$?
set -e
assert_eq "excluded bash suite is skipped (exit 0)" "0" "$rc"
assert_eq "excluded bash suite runs 0 checks" "0" "$(printf '%s' "$out" | jq -r '.summary.total')"

echo "7. run #2 regressions: env scrub, pgrp interrupt + sandbox cleanup, heavy fd3, affected-tests"

# Regression: inherited AW_HEAVY / AW_HEAVY_* / AW_SESSION_HEAVY_* are scrubbed by suite preamble.
assert_eq "preamble scrubbed inherited AW_HEAVY" "" "${AW_HEAVY:-}"
assert_eq "preamble scrubbed inherited AW_HEAVY_SLOTS" "" "${AW_HEAVY_SLOTS:-}"
assert_eq "preamble scrubbed inherited AW_SESSION_HEAVY_SLOTS" "" "${AW_SESSION_HEAVY_SLOTS:-}"

# Regression: --json mode keeps heavy: timeout diagnostics (written only to AW_HEAVY_STATUS_FD, exit 75)
# in checks[].excerpt while keeping stderr empty (both dotnet-test and real format-touched.sh).
make_scratch_repo "json-heavy-timeout"
cp "$REPO/scripts/format-touched.sh" "$SCRATCH_REPO/scripts/format-touched.sh"
chmod +x "$SCRATCH_REPO/scripts/format-touched.sh"
to_state="$TMPROOT/to-state"
mkdir -p "$to_state/bin-r1b"
cat > "$to_state/bin-r1b/heavy" <<'EOF'
#!/usr/bin/env bash
if [ -n "${AW_HEAVY_STATUS_FD:-}" ]; then
  eval "echo 'heavy: light lock timeout (stub)' >&${AW_HEAVY_STATUS_FD}"
fi
exit 75
EOF
chmod +x "$to_state/bin-r1b/heavy"
echo "// edit" >> "$SCRATCH_REPO/src/Alpha/Foo.cs"
set +e
AW_STATE_DIR="$to_state" PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json \
  >"$TMPROOT/to-json.out" 2>"$TMPROOT/to-json.err"; rc=$?
set -e
assert_eq "heavy timeout json mode exits 1" "1" "$rc"
assert_eq "heavy timeout json mode stderr empty" "" "$(cat "$TMPROOT/to-json.err")"
assert_eq "heavy timeout dotnet-format exitCode is 1 (format-touched normalizes non-130/143 failures)" "1" "$(jq -r '.checks[] | select(.kind=="dotnet-format") | .exitCode' "$TMPROOT/to-json.out")"
assert_contains "heavy timeout dotnet-format excerpt preserves fd3 diagnostic" \
  "$(jq -r '.checks[] | select(.kind=="dotnet-format") | .excerpt' "$TMPROOT/to-json.out")" \
  "heavy: light lock timeout (stub)"
assert_eq "heavy timeout dotnet-test exitCode is 75" "75" "$(jq -r '.checks[] | select(.kind=="dotnet-test") | .exitCode' "$TMPROOT/to-json.out")"
assert_contains "heavy timeout dotnet-test excerpt preserves fd3 diagnostic" \
  "$(jq -r '.checks[] | select(.kind=="dotnet-test") | .excerpt' "$TMPROOT/to-json.out")" \
  "heavy: light lock timeout (stub)"

# Regression: text mode surfaces heavy: lock-wait notices live on stderr during dotnet-format
# through the real scripts/format-touched.sh preserving caller AW_HEAVY_STATUS_FD=3.
make_scratch_repo "format-live-heavy-wait"
cp "$REPO/scripts/format-touched.sh" "$SCRATCH_REPO/scripts/format-touched.sh"
chmod +x "$SCRATCH_REPO/scripts/format-touched.sh"
fmt_state="$TMPROOT/fmt-state"
fmt_bin="$TMPROOT/fmt-bin"
mkdir -p "$fmt_state/bin-r1b" "$fmt_bin"
cat > "$fmt_bin/dotnet" <<EOF
#!/usr/bin/env bash
if [ "\${1:-}" = "format" ]; then
  echo "Formatted 1 of 1 files"
  exit 0
fi
exec "$SCRATCH_BIN/dotnet" "\$@"
EOF
chmod +x "$fmt_bin/dotnet"
cat > "$fmt_state/bin-r1b/heavy" <<'EOF'
#!/usr/bin/env bash
if [ -n "${AW_HEAVY_STATUS_FD:-}" ]; then
  eval "echo 'heavy: waiting for the light lock (format-real-stub)' >&${AW_HEAVY_STATUS_FD}"
fi
if [ "${1:-}" = "--light" ] || [ "${1:-}" = "--expensive" ]; then shift; fi
exec "$@"
EOF
chmod +x "$fmt_state/bin-r1b/heavy"
echo "// edit" >> "$SCRATCH_REPO/src/Alpha/Foo.cs"
set +e
AW_STATE_DIR="$fmt_state" PATH="$fmt_bin:$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch \
  >"$TMPROOT/fmt-live.out" 2>"$TMPROOT/fmt-live.err"; rc=$?
set -e
assert_eq "format live wait notice exits 0" "0" "$rc"
assert_contains "format live wait notice reaches stderr through real format-touched.sh" \
  "$(cat "$TMPROOT/fmt-live.err")" "heavy: waiting for the light lock (format-real-stub)"

# Regression: SIGINT and SIGTERM during bash-tests.sh --run-one stop grandchild sleep and remove temp sandbox.
for sig_spec in "INT:130" "TERM:143"; do
  sig_name="${sig_spec%%:*}"
  want_rc="${sig_spec#*:}"
  make_scratch_repo "bash-interrupt-${sig_name}"
  suite_pid_f="$TMPROOT/bi-${sig_name}.suite.pid"
  gc_pid_f="$TMPROOT/bi-${sig_name}.gc.pid"
  sb_path_f="$TMPROOT/bi-${sig_name}.sandbox"
  cat > "$SCRATCH_REPO/scripts/tests/foo.test.sh" <<EOF
#!/usr/bin/env bash
echo "\$\$" > "$suite_pid_f"
dirname "\$TMPDIR" > "$sb_path_f"
sleep 30 &
echo "\$!" > "$gc_pid_f"
wait
EOF
  chmod +x "$SCRATCH_REPO/scripts/tests/foo.test.sh"
  echo "# tweak" >> "$SCRATCH_REPO/scripts/foo.sh"
  perl -e '$SIG{INT}="DEFAULT"; $SIG{TERM}="DEFAULT"; exec @ARGV or exit 127' -- \
    env PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch \
    >"$TMPROOT/bi-${sig_name}.out" 2>"$TMPROOT/bi-${sig_name}.err" < /dev/null &
  vc_pid=$!
  for _i in $(seq 1 100); do
    [ -s "$gc_pid_f" ] && [ -s "$sb_path_f" ] && break
    sleep 0.05
  done
  suite_pid="$(cat "$suite_pid_f" 2>/dev/null || true)"
  gc_pid="$(cat "$gc_pid_f" 2>/dev/null || true)"
  sb_dir="$(cat "$sb_path_f" 2>/dev/null || true)"
  if [ -n "$suite_pid" ] && [ -n "$gc_pid" ] && [ -n "$sb_dir" ]; then
    ok "bash SIG${sig_name} test observed suite, grandchild, and sandbox"
  else
    fail "bash SIG${sig_name} test did not start cleanly (suite=$suite_pid gc=$gc_pid sb=$sb_dir)"
  fi
  kill "-$sig_name" "$vc_pid" 2>/dev/null || true
  set +e
  wait "$vc_pid"; bi_rc=$?
  set -e
  assert_eq "bash SIG${sig_name} exits ${want_rc}" "$want_rc" "$bi_rc"
  if [ -n "$suite_pid" ] && kill -0 "$suite_pid" 2>/dev/null; then
    kill -KILL "$suite_pid" 2>/dev/null || true
    fail "bash SIG${sig_name} left suite process alive"
  else
    ok "bash SIG${sig_name} stopped suite process"
  fi
  if [ -n "$gc_pid" ] && kill -0 "$gc_pid" 2>/dev/null; then
    kill -KILL "$gc_pid" 2>/dev/null || true
    fail "bash SIG${sig_name} left grandchild sleep alive"
  else
    ok "bash SIG${sig_name} stopped grandchild sleep"
  fi
  if [ -n "$sb_dir" ] && [ -e "$sb_dir" ]; then
    rm -rf "$sb_dir" 2>/dev/null || true
    fail "bash SIG${sig_name} leaked temp sandbox: $sb_dir"
  else
    ok "bash SIG${sig_name} cleaned up temp sandbox"
  fi
done

# Regression: SIGINT during dotnet-format (real format-touched.sh -> stub heavy.sh) stops heavy.sh and clears waitfile.
make_scratch_repo "format-heavy-sigint"
cp "$REPO/scripts/format-touched.sh" "$SCRATCH_REPO/scripts/format-touched.sh"
chmod +x "$SCRATCH_REPO/scripts/format-touched.sh"
fh_state="$TMPROOT/fh-state"
fh_waitfile="$fh_state/locks/heavy-wait/holder.wait"
fh_pid_f="$TMPROOT/fh-heavy.pid"
mkdir -p "$fh_state/bin-r1b" "$fh_state/locks/heavy-wait"
cat > "$fh_state/bin-r1b/heavy" <<EOF
#!/usr/bin/env bash
echo "\$\$" > "$fh_pid_f"
echo '{"lock":"light"}' > "$fh_waitfile"
trap 'rm -f "$fh_waitfile"; exit 143' TERM INT
sleep 30 &
wait
EOF
chmod +x "$fh_state/bin-r1b/heavy"
echo "// edit" >> "$SCRATCH_REPO/src/Alpha/Foo.cs"
perl -e '$SIG{INT}="DEFAULT"; $SIG{TERM}="DEFAULT"; exec @ARGV or exit 127' -- \
  env AW_STATE_DIR="$fh_state" PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch \
  >"$TMPROOT/fh.out" 2>"$TMPROOT/fh.err" < /dev/null &
vc_pid=$!
for _i in $(seq 1 100); do
  [ -s "$fh_pid_f" ] && [ -f "$fh_waitfile" ] && break
  sleep 0.05
done
fh_pid="$(cat "$fh_pid_f" 2>/dev/null || true)"
kill -INT "$vc_pid" 2>/dev/null || true
set +e
wait "$vc_pid"; fh_rc=$?
set -e
assert_eq "format+heavy SIGINT exits 130" "130" "$fh_rc"
if [ -n "$fh_pid" ] && kill -0 "$fh_pid" 2>/dev/null; then
  kill -KILL "$fh_pid" 2>/dev/null || true
  fail "format+heavy SIGINT left heavy.sh alive"
else
  ok "format+heavy SIGINT stopped heavy.sh"
fi
assert_eq "format+heavy SIGINT let heavy.sh clear waitfile" "absent" "$([ -e "$fh_waitfile" ] && echo present || echo absent)"

# Regression: POSIX ps -A -o pgid= -o stat= works on this host.
set +e
ps_posix_out="$(ps -A -o pgid= -o stat= 2>&1)"; ps_posix_rc=$?
set -e
assert_eq "POSIX ps -A -o pgid= -o stat= exits 0" "0" "$ps_posix_rc"
if awk '$1 ~ /^[0-9]+$/ && length($2) > 0 { ok=1; exit } END { exit ok ? 0 : 1 }' <<< "$ps_posix_out"; then
  ok "POSIX ps -A -o pgid= -o stat= emits numeric pgid and stat"
else
  fail "POSIX ps -A -o pgid= -o stat= unexpected output: $(printf '%s' "$ps_posix_out" | head -n 3)"
fi

# Regression: pgrp_running fail-safe guards (ps -A exit 1, ps -A empty output, awk exit 1) exercised end-to-end
# through scripts/verify-changed.sh: leader exits on SIGTERM (zombie) while a grandchild ignores SIGTERM briefly.
# Without the fail-safe guards, verify-changed.sh would return immediately while the grandchild is still alive.
make_scratch_repo "pgrp-failsafe-guards"
real_ps="$(command -v ps)"
real_awk="$(command -v awk)"
for fs_mode in ps_fail ps_empty awk_fail; do
  fs_bin="$TMPROOT/fs-bin-$fs_mode"
  fs_gc_pid_f="$TMPROOT/fs-gc-$fs_mode.pid"
  fs_gc_done_f="$TMPROOT/fs-gc-$fs_mode.done"
  mkdir -p "$fs_bin"
  rm -f "$fs_gc_pid_f" "$fs_gc_done_f"
  if [ "$fs_mode" = "ps_fail" ] || [ "$fs_mode" = "ps_empty" ]; then
    cat > "$fs_bin/ps" <<EOF
#!/usr/bin/env bash
if [ "\${1:-}" = "-A" ]; then
  if [ "$fs_mode" = "ps_fail" ]; then exit 1; fi
  exit 0
fi
exec "$real_ps" "\$@"
EOF
    chmod +x "$fs_bin/ps"
  else
    cat > "$fs_bin/awk" <<EOF
#!/usr/bin/env bash
case " \$* " in
  *" -v g="*) exit 1 ;;
esac
exec "$real_awk" "\$@"
EOF
    chmod +x "$fs_bin/awk"
  fi
  cat > "$SCRATCH_REPO/scripts/check-prose.sh" <<EOF
#!/usr/bin/env bash
trap 'exit 0' TERM
perl -e '\$SIG{TERM} = "IGNORE"; open my \$f, ">", \$ARGV[0] or exit 1; print \$f "\$\$\n"; close \$f; select(undef, undef, undef, 1.5); open my \$d, ">", \$ARGV[1] or exit 1; print \$d "done\n"; close \$d' "$fs_gc_pid_f" "$fs_gc_done_f" &
sleep 30
EOF
  chmod +x "$SCRATCH_REPO/scripts/check-prose.sh"
  echo "edit $fs_mode" >> "$SCRATCH_REPO/docs/guide.md"
  PATH="$fs_bin:$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch \
    >"$TMPROOT/fs-$fs_mode.out" 2>"$TMPROOT/fs-$fs_mode.err" < /dev/null &
  vc_pid=$!
  for _i in $(seq 1 100); do
    [ -s "$fs_gc_pid_f" ] && break
    sleep 0.05
  done
  gc_pid="$(cat "$fs_gc_pid_f" 2>/dev/null || true)"
  if [ -n "$gc_pid" ]; then
    ok "pgrp fail-safe ($fs_mode): observed grandchild pid"
  else
    fail "pgrp fail-safe ($fs_mode): grandchild did not start"
  fi
  kill -TERM "$vc_pid" 2>/dev/null || true
  set +e
  wait "$vc_pid"; fs_rc=$?
  set -e
  assert_eq "pgrp fail-safe ($fs_mode): exits 143" "143" "$fs_rc"
  if [ -n "$gc_pid" ] && kill -0 "$gc_pid" 2>/dev/null; then
    kill -KILL "$gc_pid" 2>/dev/null || true
    fail "pgrp fail-safe ($fs_mode): returned while grandchild still alive (pid=$gc_pid)"
  else
    ok "pgrp fail-safe ($fs_mode): waited until grandchild exited (no orphan)"
  fi
  assert_eq "pgrp fail-safe ($fs_mode): grandchild completed before exit" "done" "$(cat "$fs_gc_done_f" 2>/dev/null || true)"
done

# Regression: SIGINT through real verify-changed.sh -> real format-touched.sh -> real heavy.sh -> TERM-ignoring dotnet stub
# lets heavy.sh finish end_group() (5s TERM + KILL) and release() with zero orphaned dotnet processes and zero leftover locks.
make_scratch_repo "real-heavy-sigint"
cp "$REPO/scripts/format-touched.sh" "$SCRATCH_REPO/scripts/format-touched.sh"
chmod +x "$SCRATCH_REPO/scripts/format-touched.sh"
rh_state="$TMPROOT/rh-state"
rh_locks="$rh_state/locks"
rh_bin="$TMPROOT/rh-bin"
rh_dotnet_pid_f="$TMPROOT/rh-dotnet.pid"
mkdir -p "$rh_state/bin-r1b" "$rh_locks" "$rh_bin"
ln -s "$REPO/scripts/heavy.sh" "$rh_state/bin-r1b/heavy"
echo '0::/test.slice' > "$TMPROOT/rh-cgroup"
printf '#!/usr/bin/env bash\nexit 1\n' > "$rh_bin/systemd-run"
chmod +x "$rh_bin/systemd-run"
cat > "$rh_bin/dotnet" <<EOF
#!/usr/bin/env bash
if [ "\${1:-}" = "format" ]; then
  exec perl -e '\$SIG{TERM} = "IGNORE"; \$SIG{INT} = "IGNORE"; open my \$f, ">", \$ARGV[0] or exit 1; print \$f "\$\$\n"; close \$f; sleep 60' "$rh_dotnet_pid_f"
fi
exec "$SCRATCH_BIN/dotnet" "\$@"
EOF
chmod +x "$rh_bin/dotnet"
echo "// edit" >> "$SCRATCH_REPO/src/Alpha/Foo.cs"
perl -e '$SIG{INT}="DEFAULT"; $SIG{TERM}="DEFAULT"; exec @ARGV or exit 127' -- \
  env AW_STATE_DIR="$rh_state" AW_HEAVY_TEST_CGROUP="$TMPROOT/rh-cgroup" AW_HEAVY_TEST_PATH="$rh_bin" \
  AW_HEAVY_SESSION_PID="$$" AW_HEAVY_MIN_FREE_MB=0 AW_HEAVY_MIN_FREE_HIGH_MB=0 \
  PATH="$rh_bin:$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch \
  >"$TMPROOT/rh.out" 2>"$TMPROOT/rh.err" < /dev/null &
vc_pid=$!
for _i in $(seq 1 120); do
  [ -s "$rh_dotnet_pid_f" ] && [ -f "$rh_locks/heavy-light.lock/owner" ] && [ -f "$rh_locks/heavy-light.lock.job" ] && break
  sleep 0.05
done
rh_dotnet_pid="$(cat "$rh_dotnet_pid_f" 2>/dev/null || true)"
if [ -n "$rh_dotnet_pid" ] && [ -f "$rh_locks/heavy-light.lock/owner" ]; then
  ok "real heavy SIGINT test observed dotnet stub and light lock"
else
  fail "real heavy SIGINT test did not acquire light lock (pid=$rh_dotnet_pid)"
fi
rh_t0=$SECONDS
kill -INT "$vc_pid" 2>/dev/null || true
set +e
wait "$vc_pid"; rh_rc=$?
set -e
rh_elapsed=$((SECONDS - rh_t0))
assert_eq "real heavy SIGINT exits 130" "130" "$rh_rc"
if [ -n "$rh_dotnet_pid" ] && kill -0 "$rh_dotnet_pid" 2>/dev/null; then
  kill -KILL "$rh_dotnet_pid" 2>/dev/null || true
  fail "real heavy SIGINT left TERM-ignoring dotnet stub orphaned (pid=$rh_dotnet_pid)"
else
  ok "real heavy SIGINT stopped TERM-ignoring dotnet stub (no orphan)"
fi
rh_leftover_locks="$(find "$rh_locks" \( -name 'heavy-light.lock*' -o -path '*/heavy-session/*.lock*' \) 2>/dev/null | LC_ALL=C sort | tr '\n' ' ')"
assert_eq "real heavy SIGINT left zero lock/job/owner files" "" "$rh_leftover_locks"
if [ "$rh_elapsed" -ge 4 ] && [ "$rh_elapsed" -lt 25 ]; then
  ok "real heavy SIGINT waited for heavy.sh end_group() (${rh_elapsed}s)"
else
  fail "real heavy SIGINT unexpected elapsed=${rh_elapsed}s (expected 4..24s)"
fi

# Regression: format-touched.sh preserves writable caller AW_HEAVY_STATUS_FD > 2 and falls back to 3>&2 otherwise.
make_scratch_repo "format-status-fd-validate"
fdv_state="$TMPROOT/fdv-state"
fdv_bin="$TMPROOT/fdv-bin"
mkdir -p "$fdv_state/bin-r1b" "$fdv_bin"
cat > "$fdv_state/bin-r1b/heavy" <<'EOF'
#!/usr/bin/env bash
if [ -n "${AW_HEAVY_STATUS_FD:-}" ]; then
  eval "echo 'heavy: status-fd-probe' >&${AW_HEAVY_STATUS_FD}"
fi
if [ "${1:-}" = "--light" ] || [ "${1:-}" = "--expensive" ]; then shift; fi
exec "$@"
EOF
chmod +x "$fdv_state/bin-r1b/heavy"
cat > "$fdv_bin/dotnet" <<'EOF'
#!/usr/bin/env bash
echo "Formatted 1 of 1 files"
exit 0
EOF
chmod +x "$fdv_bin/dotnet"

(cd "$SCRATCH_REPO" && AW_HEAVY="$fdv_state/bin-r1b/heavy" AW_HEAVY_STATUS_FD=3 PATH="$fdv_bin:$PATH" \
  /bin/bash "$REPO/scripts/format-touched.sh" src/Alpha/Foo.cs \
  3>"$TMPROOT/fdv-3.fd3" >"$TMPROOT/fdv-3.out" 2>"$TMPROOT/fdv-3.err")
assert_contains "format-touched preserves writable AW_HEAVY_STATUS_FD=3" "$(cat "$TMPROOT/fdv-3.fd3")" "heavy: status-fd-probe"
assert_eq "format-touched AW_HEAVY_STATUS_FD=3 keeps fd 2 clean" "" "$(cat "$TMPROOT/fdv-3.err")"

for fdv_val in "2" "1" "99"; do
  (cd "$SCRATCH_REPO" && AW_HEAVY="$fdv_state/bin-r1b/heavy" AW_HEAVY_STATUS_FD="$fdv_val" PATH="$fdv_bin:$PATH" \
    /bin/bash "$REPO/scripts/format-touched.sh" src/Alpha/Foo.cs \
    >"$TMPROOT/fdv-${fdv_val}.out" 2>"$TMPROOT/fdv-${fdv_val}.err")
  assert_contains "format-touched AW_HEAVY_STATUS_FD=$fdv_val routes notice to live stderr" "$(cat "$TMPROOT/fdv-${fdv_val}.err")" "heavy: status-fd-probe"
  assert_not_contains "format-touched AW_HEAVY_STATUS_FD=$fdv_val does not swallow into stdout" "$(cat "$TMPROOT/fdv-${fdv_val}.out")" "heavy: status-fd-probe"
done

(cd "$SCRATCH_REPO" && AW_HEAVY="$fdv_state/bin-r1b/heavy" AW_HEAVY_STATUS_FD=3 PATH="$fdv_bin:$PATH" \
  /bin/bash "$REPO/scripts/format-touched.sh" src/Alpha/Foo.cs \
  3</dev/null >"$TMPROOT/fdv-ro.out" 2>"$TMPROOT/fdv-ro.err")
assert_contains "format-touched read-only AW_HEAVY_STATUS_FD=3 routes notice to live stderr" "$(cat "$TMPROOT/fdv-ro.err")" "heavy: status-fd-probe"
assert_not_contains "format-touched read-only AW_HEAVY_STATUS_FD=3 does not swallow into stdout" "$(cat "$TMPROOT/fdv-ro.out")" "heavy: status-fd-probe"

# Regression: affected_from_files fails closed on missing path, directory, and unreadable file, and handles nested Import.
make_scratch_repo "affected-fail-closed"
# shellcheck source=../ci/affected-tests.sh
. "$REPO/scripts/ci/affected-tests.sh"
TREE="$SCRATCH_REPO"
set +e
affected_from_files "$TMPROOT/does-not-exist.txt" >/dev/null 2>"$TMPROOT/aff-miss.err"; aff_rc=$?
set -e
assert_eq "affected_from_files missing file exits 1" "1" "$aff_rc"
assert_contains "affected_from_files missing file reports error" "$(cat "$TMPROOT/aff-miss.err")" "cannot read changed-files list"

set +e
affected_from_files "" </dev/null >/dev/null 2>"$TMPROOT/aff-empty-arg.err"; aff_rc=$?
set -e
assert_eq "affected_from_files empty path arg exits 1" "1" "$aff_rc"
assert_contains "affected_from_files empty path arg reports error" "$(cat "$TMPROOT/aff-empty-arg.err")" "cannot read changed-files list"

set +e
affected_from_files "$SCRATCH_REPO" >/dev/null 2>"$TMPROOT/aff-dir.err"; aff_rc=$?
set -e
assert_eq "affected_from_files directory exits 1" "1" "$aff_rc"

unreadable_f="$TMPROOT/unreadable.txt"
echo "src/Core/Base.cs" > "$unreadable_f"
chmod 000 "$unreadable_f"
if [ "$(id -u)" -ne 0 ]; then
  set +e
  affected_from_files "$unreadable_f" >/dev/null 2>"$TMPROOT/aff-unr.err"; aff_rc=$?
  set -e
  assert_eq "affected_from_files unreadable file exits 1" "1" "$aff_rc"
fi
chmod 600 "$unreadable_f"

empty_f="$TMPROOT/empty.txt"
: > "$empty_f"
set +e
aff_out="$(affected_from_files "$empty_f")"; aff_rc=$?
set -e
assert_eq "affected_from_files empty file exits 0" "0" "$aff_rc"
assert_eq "affected_from_files empty file outputs nothing" "" "$aff_out"

mkdir -p "$SCRATCH_REPO/tests/Gamma.Tests" "$SCRATCH_REPO/props/inner"
cat > "$SCRATCH_REPO/tests/Gamma.Tests/Gamma.Tests.csproj" <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <Import Project="../../props/outer.props" />
</Project>
EOF
cat > "$SCRATCH_REPO/props/outer.props" <<'EOF'
<Project>
  <Import Project="inner/inner.props" />
</Project>
EOF
cat > "$SCRATCH_REPO/props/inner/inner.props" <<'EOF'
<Project>
  <ItemGroup>
    <ProjectReference Include="../../src/Core/Core.csproj" />
  </ItemGroup>
</Project>
EOF
aff_out="$(printf 'src/Core/Base.cs\n' | affected_from_files | tr '\n' ',')"
assert_eq "nested Import resolves relative to importing props dir" "tests/Alpha.Tests,tests/Gamma.Tests," "$aff_out"

echo "8. clean repo (no changes) and real repo dry-run smoke"

make_scratch_repo "no-changes"
set +e
out="$(PATH="$SCRATCH_BIN:$PATH" /bin/bash "$SCRIPT" --root "$SCRATCH_REPO" --no-fetch --json)"; rc=$?
set -e
assert_eq "clean repo exits 0" "0" "$rc"
assert_eq "clean repo runs 0 checks" "0" "$(printf '%s' "$out" | jq -r '.summary.total')"

set +e
out="$(/bin/bash "$SCRIPT" --root "$REPO" --base HEAD --dry-run --json 2>"$TMPROOT/real.err")"; rc=$?
set -e
assert_eq "real repo --dry-run --json exits 0" "0" "$rc"
assert_eq "real repo --dry-run --json stderr empty" "" "$(cat "$TMPROOT/real.err")"
assert_eq "real repo --dry-run --json valid" "true" "$(printf '%s' "$out" | jq -r '.ok')"

echo "verify-changed: $PASS passed, $FAIL failed"
[ "$FAIL" -eq 0 ]
