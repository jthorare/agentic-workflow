#!/usr/bin/env bash
# scripts/tests/check-serena-config.test.sh — tests for scripts/check-serena-config.sh.
set -euo pipefail

# Temp-dir cleanup (#3262): every mktemp this suite makes is recorded and removed when it exits.
__aw_tmp_reg="$(command mktemp)"
mktemp() { local p; p="$(command mktemp "$@")" || return; printf '%s\n' "$p" >>"$__aw_tmp_reg"; printf '%s\n' "$p"; }
__aw_tmp_clean() { local rc=$? p; while IFS= read -r p; do [ -z "$p" ] || { chmod -R u+rwX "$p" 2>/dev/null || true; rm -rf "$p" || true; }; done <"$__aw_tmp_reg"; rm -f "$__aw_tmp_reg"; exit "$rc"; }
trap __aw_tmp_clean EXIT

DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SCRIPT="$DIR/../check-serena-config.sh"

# make_fixture: creates a clean, passing C# fixture repo and prints its path.
make_fixture() {
  local d
  d="$(mktemp -d)"
  mkdir -p "$d/.serena" "$d/.agents/rules"
  : > "$d/App.slnx"
  cat > "$d/.serena/project.yml" <<'YAML'
project_name: sample
language_servers:
  - csharp
read_only: true
excluded_tools:
  - execute_shell_command
  - read_file
activation_command:
YAML
  cat > "$d/.agents/rules/mcp-servers.md" <<'MD'
---
description: MCP servers
globs: []
alwaysApply: true
---

| Server | Purpose | Use instead of |
|--------|---------|----------------|
| `serena` | LSP symbol navigation | File search |

| Task | Tool |
|------|------|
| Define | `serena: find_symbol` |
| References | `serena: find_referencing_symbols` |
| Overview | `serena: get_symbols_overview` |
MD
  printf '%s' "$d"
}

run_case() {
  local name="$1" want_rc="$2" want_pattern="$3"
  shift 3
  local out rc=0
  out="$(bash "$SCRIPT" "$@" 2>&1)" || rc=$?
  if [ "$rc" -ne "$want_rc" ]; then
    printf 'FAIL: %s (expected exit %s, got %s)\n%s\n' "$name" "$want_rc" "$rc" "$out"
    exit 1
  fi
  if [ -n "$want_pattern" ] && ! grep -qE -- "$want_pattern" <<< "$out"; then
    printf 'FAIL: %s (output did not match /%s/)\n%s\n' "$name" "$want_pattern" "$out"
    exit 1
  fi
  echo "PASS: $name"
}

# 1. Valid block-sequence `- csharp` fixture passes with exit 0.
f_ok="$(make_fixture)"
run_case "block-sequence - csharp passes" 0 '^PASS:' --root "$f_ok"

# 2. Inline [typescript] fails with measured/limit/fix.
f_ts="$(make_fixture)"
sed 's/^  - csharp$//' "$f_ts/.serena/project.yml" | sed 's/^language_servers:$/language_servers: [typescript]/' > "$f_ts/.serena/project.yml.new"
mv "$f_ts/.serena/project.yml.new" "$f_ts/.serena/project.yml"
run_case "inline [typescript] fails" 1 '^FAIL: \.serena/project\.yml measured: .*limit: .*fix: ' --root "$f_ts"

# 3. Inline [csharp] fails (does not match scripts/serena-docker regex).
f_inline="$(make_fixture)"
sed 's/^  - csharp$//' "$f_inline/.serena/project.yml" | sed 's/^language_servers:$/language_servers: [csharp]/' > "$f_inline/.serena/project.yml.new"
mv "$f_inline/.serena/project.yml.new" "$f_inline/.serena/project.yml"
run_case "inline [csharp] fails" 1 '^FAIL: \.serena/project\.yml measured: .*limit: block-sequence .*fix: ' --root "$f_inline"

# 3b. Legacy `languages:` key fails (crashes Serena >= 1.7 under :ro mount).
f_legacy="$(make_fixture)"
sed 's/^language_servers:$/languages:/' "$f_legacy/.serena/project.yml" > "$f_legacy/.serena/project.yml.new"
mv "$f_legacy/.serena/project.yml.new" "$f_legacy/.serena/project.yml"
run_case "legacy languages: key fails" 1 '^FAIL: \.serena/project\.yml measured: languages:, limit: block-sequence .*fix: ' --root "$f_legacy"

# 3c. Non-C# repo without *.slnx/*.csproj passes with typescript.
f_noncs="$(make_fixture)"
rm -f "$f_noncs/App.slnx"
sed 's/^  - csharp$/  - typescript/' "$f_noncs/.serena/project.yml" > "$f_noncs/.serena/project.yml.new"
mv "$f_noncs/.serena/project.yml.new" "$f_noncs/.serena/project.yml"
run_case "non-C# repo with typescript passes" 0 '^PASS:' --root "$f_noncs"

# 4. Missing read_only: true fails.
f_ro="$(make_fixture)"
sed 's/^read_only: true$/read_only: false/' "$f_ro/.serena/project.yml" > "$f_ro/.serena/project.yml.new"
mv "$f_ro/.serena/project.yml.new" "$f_ro/.serena/project.yml"
run_case "read_only: false fails" 1 '^FAIL: \.serena/project\.yml measured: .*limit: read_only: true, fix: ' --root "$f_ro"

# 5. Missing read_file in excluded_tools fails.
f_rf="$(make_fixture)"
grep -v 'read_file' "$f_rf/.serena/project.yml" > "$f_rf/.serena/project.yml.new"
mv "$f_rf/.serena/project.yml.new" "$f_rf/.serena/project.yml"
run_case "missing read_file exclusion fails" 1 '^FAIL: \.serena/project\.yml measured: .*read_file.*limit: .*fix: ' --root "$f_rf"

# 6. Missing execute_shell_command in excluded_tools fails.
f_sh="$(make_fixture)"
grep -v 'execute_shell_command' "$f_sh/.serena/project.yml" > "$f_sh/.serena/project.yml.new"
mv "$f_sh/.serena/project.yml.new" "$f_sh/.serena/project.yml"
run_case "missing execute_shell_command exclusion fails" 1 '^FAIL: \.serena/project\.yml measured: .*execute_shell_command.*limit: .*fix: ' --root "$f_sh"

# 7. Non-empty activation_command fails.
f_act="$(make_fixture)"
sed 's/^activation_command:$/activation_command: echo hi/' "$f_act/.serena/project.yml" > "$f_act/.serena/project.yml.new"
mv "$f_act/.serena/project.yml.new" "$f_act/.serena/project.yml"
run_case "non-empty activation_command fails" 1 '^FAIL: \.serena/project\.yml measured: activation_command=echo hi, limit: empty activation_command, fix: ' --root "$f_act"

# 8. Unknown serena tool name fails.
f_tool="$(make_fixture)"
sed 's/find_referencing_symbols/get_symbol_usages/' "$f_tool/.agents/rules/mcp-servers.md" > "$f_tool/.agents/rules/mcp-servers.md.new"
mv "$f_tool/.agents/rules/mcp-servers.md.new" "$f_tool/.agents/rules/mcp-servers.md"
run_case "unknown serena tool fails" 1 '^FAIL: \.agents/rules/mcp-servers\.md measured: unknown tool serena:get_symbol_usages, limit: .*fix: ' --root "$f_tool"

# 9. mcp-servers.md > 3072 bytes fails with measured/limit/fix.
f_big="$(make_fixture)"
awk 'BEGIN { for (i = 0; i < 3200; i++) printf "x"; printf "\n" }' >> "$f_big/.agents/rules/mcp-servers.md"
run_case "mcp-servers.md > 3072 bytes fails" 1 '^FAIL: \.agents/rules/mcp-servers\.md measured: [0-9]+ bytes, limit: 3072 bytes, fix: ' --root "$f_big"

# 10. Missing backticked server table row fails.
f_tbl="$(make_fixture)"
grep -v '| `serena` |' "$f_tbl/.agents/rules/mcp-servers.md" > "$f_tbl/.agents/rules/mcp-servers.md.new"
mv "$f_tbl/.agents/rules/mcp-servers.md.new" "$f_tbl/.agents/rules/mcp-servers.md"
run_case "missing server table row fails" 1 '^FAIL: \.agents/rules/mcp-servers\.md measured: .*limit: .*fix: ' --root "$f_tbl"

# 11. Bad --root exits 2.
run_case "nonexistent --root exits 2" 2 '^ERR:' --root "/nonexistent/serena-check-path-$$"
run_case "unknown flag exits 2" 2 '^ERR:' --bogus-flag

# 12. Live repository passes.
run_case "live repo passes" 0 '^PASS:' --root "$DIR/../.."

# 13. scripts/serena-docker hardening, per-worktree isolation, and MAX_CONTAINERS cap (stubbed docker).
test_serena_docker_wrapper() {
  local stub_bin args_file wt1 wt2 out rc name1 name2
  stub_bin="$(mktemp -d)"
  args_file="$(mktemp)"
  wt1="$(mktemp -d)/repo-a"
  wt2="$(mktemp -d)/repo-a"
  mkdir -p "$wt1/.serena" "$wt2/.serena"
  cat > "$wt1/.serena/project.yml" <<'YAML'
language_servers:
  - csharp
YAML
  cp "$wt1/.serena/project.yml" "$wt2/.serena/project.yml"

  cat > "$stub_bin/docker" <<'STUB'
#!/usr/bin/env bash
case "${1:-}" in
  images) echo "img123456" ;;
  image)
    if [ "${2:-}" = "inspect" ]; then
      printf '%s\n' "${STUB_OFFLINE_LABEL-1}"
    fi
    ;;
  ps)
    if [ "${STUB_PS_FAIL:-0}" = "1" ]; then
      echo "Cannot connect to the Docker daemon" >&2
      exit 1
    fi
    printf '%s' "${STUB_RUNNING_CONTAINERS:-}"
    ;;
  run) printf '%s\n' "$@" > "${STUB_ARGS_FILE}" ;;
  *) exit 0 ;;
esac
STUB
  chmod +x "$stub_bin/docker"

  # Run in wt1 and verify hardening flags + v2 C# image + :ro project.yml mount + Linux DAC caps.
  (cd "$wt1" && PATH="$stub_bin:$PATH" STUB_ARGS_FILE="$args_file" bash "$DIR/../serena-docker")
  for flag in "--memory=4g" "--cpus=2" "--cap-drop=ALL" "--cap-add=DAC_OVERRIDE" "--cap-add=DAC_READ_SEARCH" "--security-opt=no-new-privileges" "--network=none" "serena-local:v2-csharp"; do
    grep -qxF -- "$flag" "$args_file" || { echo "FAIL: serena-docker missing flag $flag"; cat "$args_file"; exit 1; }
  done
  grep -qE '\.serena/project\.yml:/workspaces/projects/[^:]+/\.serena/project\.yml:ro$' "$args_file" \
    || { echo "FAIL: serena-docker did not mount .serena/project.yml :ro"; cat "$args_file"; exit 1; }
  name1="$(awk '$0 == "--name" { getline; print; exit }' "$args_file")"

  # Run in wt2 (same basename, different path) and confirm distinct worktree container hash.
  (cd "$wt2" && PATH="$stub_bin:$PATH" STUB_ARGS_FILE="$args_file" bash "$DIR/../serena-docker")
  name2="$(awk '$0 == "--name" { getline; print; exit }' "$args_file")"
  if [ "$name1" = "$name2" ] || ! grep -qE '^serena-repo-a-[0-9a-f]{8}$' <<< "$name1"; then
    echo "FAIL: serena-docker did not isolate worktree container names ($name1 vs $name2)"
    exit 1
  fi
  echo "PASS: serena-docker hardens container, mounts project.yml :ro, selects v2-csharp image, and isolates worktree names"

  # Verify stale C# image missing offline label fails fast with rebuild hint.
  rc=0
  out="$(cd "$wt1" && PATH="$stub_bin:$PATH" STUB_ARGS_FILE="$args_file" STUB_OFFLINE_LABEL="" bash "$DIR/../serena-docker" 2>&1)" || rc=$?
  if [ "$rc" -ne 1 ] || ! grep -q 'org.agentic-workflow.serena.csharp.offline=1' <<< "$out"; then
    echo "FAIL: serena-docker should reject stale C# image lacking offline label (got rc=$rc: $out)"
    exit 1
  fi
  echo "PASS: serena-docker rejects stale C# image lacking offline label"

  # Verify MAX_CONTAINERS=4 blocks starting a 5th concurrent container BEFORE creating .serena/cache.
  local wt_cap
  wt_cap="$(mktemp -d)/repo-cap"
  mkdir -p "$wt_cap/.serena"
  cp "$wt1/.serena/project.yml" "$wt_cap/.serena/project.yml"
  rc=0
  out="$(cd "$wt_cap" && PATH="$stub_bin:$PATH" STUB_ARGS_FILE="$args_file" \
    STUB_RUNNING_CONTAINERS="$(printf 'serena-a-11111111\nserena-b-22222222\nserena-c-33333333\nserena-d-44444444\n')" \
    bash "$DIR/../serena-docker" 2>&1)" || rc=$?
  if [ "$rc" -ne 1 ] || ! grep -q 'MAX_CONTAINERS=4' <<< "$out" || [ -d "$wt_cap/.serena/cache" ]; then
    echo "FAIL: serena-docker should block at MAX_CONTAINERS=4 before mkdir (got rc=$rc, cache_exists=$([ -d "$wt_cap/.serena/cache" ] && echo yes || echo no): $out)"
    exit 1
  fi
  echo "PASS: serena-docker enforces MAX_CONTAINERS=4 before creating .serena dirs"

  # Verify docker ps failure surfaces diagnostic stderr rather than exiting silently.
  rc=0
  out="$(cd "$wt1" && PATH="$stub_bin:$PATH" STUB_ARGS_FILE="$args_file" STUB_PS_FAIL=1 bash "$DIR/../serena-docker" 2>&1)" || rc=$?
  if [ "$rc" -ne 1 ] || ! grep -q 'Cannot connect to the Docker daemon' <<< "$out"; then
    echo "FAIL: serena-docker should surface docker ps error (got rc=$rc: $out)"
    exit 1
  fi
  echo "PASS: serena-docker surfaces docker ps failure diagnostics"

  # Verify missing .serena/project.yml omits the explicit project.yml mount (repo :ro mount remains).
  local wt_no_yml
  wt_no_yml="$(mktemp -d)/repo-noyml"
  mkdir -p "$wt_no_yml"
  (cd "$wt_no_yml" && PATH="$stub_bin:$PATH" STUB_ARGS_FILE="$args_file" bash "$DIR/../serena-docker")
  if grep -q 'project\.yml:ro$' "$args_file"; then
    echo "FAIL: serena-docker mounted nonexistent project.yml"
    cat "$args_file"
    exit 1
  fi
  echo "PASS: serena-docker omits explicit project.yml mount when absent"
}
test_serena_docker_wrapper

# 14. scripts/serena-docker stops an idle container and starts it again for the next request, on one MCP connection (#7566).
test_serena_docker_parking() {
  local dir stub_bin out
  dir="$(mktemp -d)"; stub_bin="$dir/bin"
  mkdir -p "$stub_bin" "$dir/repo"
  # The container: answers every request with its own number, and ends when 'docker stop' kills it or stdin closes.
  cat > "$stub_bin/docker" <<'STUB'
#!/usr/bin/env bash
case "$1" in
  images) echo img ;;
  ps) cat "$STUB_DIR/others" 2>/dev/null || true ;;
  stop) echo stop >> "$STUB_DIR/log"; echo "$4"; kill "$(cat "$STUB_DIR/pid")" ;;
  run)
    echo run >> "$STUB_DIR/log"; echo $$ > "$STUB_DIR/pid"
    n="$(grep -c run "$STUB_DIR/log")"
    while IFS= read -r line; do
      echo "$line" >> "$STUB_DIR/seen.$n"
      case "$line" in
        *slow*) sleep 3 ;;
      esac
      case "$line" in *'"id":'*) id="${line##*\"id\":}"; echo "{\"jsonrpc\":\"2.0\",\"id\":${id%%[,\}]*},\"result\":{\"box\":$n}}" ;; esac
    done ;;
esac
STUB
  chmod +x "$stub_bin/docker"
  _serena() { (cd "$dir/repo" && PATH="$stub_bin:$PATH" STUB_DIR="$dir" AW_SERENA_IDLE_SECONDS="$1" bash "$DIR/../serena-docker" 2>"$dir/stderr") || { echo "FAIL: serena-docker ended with $?: $(cat "$dir/stderr")"; exit 1; }; }

  # Waits for the event itself, so a busy computer can't make the test fail.
  _until() { local i; for i in $(seq 1 600); do grep -qs "$1" "$2" && return 0; sleep 0.1; done; echo "no $1 in $2" >> "$dir/stderr"; }

  out="$({
    echo '{"method":"initialize","id":0}'; echo '{"method":"notifications/initialized"}'; echo '{"method":"tools/call","params":"slow","id":1}'
    _until stop "$dir/log"                               # 3 s in the call, then 1 s idle
    echo '{"method":"notifications/cancelled"}'; echo '{"method":"ping","id":2}'; echo '{"method":"tools/call","id":3}'
    _until tools/call "$dir/seen.2"
  } | _serena 1)"
  # The long call was answered by the first container, the ping by none, the last call by the second; its initialize answer stays hidden.
  if [ "$(grep -o '"id":[0-9]*\|"box":[0-9]*' <<< "$out" | sort | tr '\n' ' ')" != '"box":1 "box":1 "box":2 "id":0 "id":1 "id":2 "id":3 ' ]; then
    echo "FAIL: serena-docker parking answered: $out; $(cat "$dir/stderr")"; exit 1
  fi
  if [ "$(head -3 "$dir/log" | tr '\n' ' ')" != "run stop run " ] \
    || [ "$(grep -o '"method":"[a-z/]*"' "$dir/seen.2" | tr '\n' ' ')" != '"method":"initialize" "method":"notifications/initialized" "method":"tools/call" ' ]; then
    echo "FAIL: serena-docker parking ran: $(cat "$dir/log"); second container saw: $(cat "$dir/seen.2")"; exit 1
  fi
  echo "PASS: serena-docker stops an idle container, never one with a call open, and starts it again for the next request"

  rm -f "$dir/log"
  out="$({ echo '{"method":"initialize","id":0}'; _until stop "$dir/log"; printf 'serena-a\nserena-b\nserena-c\nserena-d\n' > "$dir/others"; echo '{"method":"tools/call","id":1}'; } | _serena 1)"
  grep -q '"error".*at most 4' <<< "$out" && [ "$(grep -c run "$dir/log")" = 1 ] \
    || { echo "FAIL: a parked serena-docker started over MAX_CONTAINERS: $out"; exit 1; }
  echo "PASS: a parked serena-docker answers with an error while MAX_CONTAINERS others run"

  rm -f "$dir/log" "$dir/others"
  { echo '{"method":"initialize","id":0}'; sleep 2; } | _serena 0 > /dev/null
  grep -q stop "$dir/log" && { echo "FAIL: AW_SERENA_IDLE_SECONDS=0 still stopped the container"; exit 1; }
  echo "PASS: AW_SERENA_IDLE_SECONDS=0 never stops the container"
}
test_serena_docker_parking
