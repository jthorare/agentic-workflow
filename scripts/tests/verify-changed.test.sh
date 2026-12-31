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

# Isolate HOME and AW_STATE_DIR so nothing leaks to the real user environment.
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

echo "6. clean repo (no changes) and real repo dry-run smoke"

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
