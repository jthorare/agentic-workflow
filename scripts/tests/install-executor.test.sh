#!/usr/bin/env bash
# scripts/install-executor.sh in disposable homes with stub claude and codex CLIs and a stub Executor in place of the download:
# on, repeated on, a user's own entry, the entry of our older gateway, usage data off, no key in any config, rollback and off.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
# For the lines with several tests: set -e does not stop on the first test of an && list.
fail() { echo "FAIL: line $1"; exit 1; }
export HOME="$work/home" AW_STATE_DIR="$work/state" AW_DRY_RUN=0
export CODEX_HOME="$HOME/.codex" CLAUDE_CONFIG_DIR="$HOME/.claude" CLAUDE_DIR="$HOME/.claude"
export CURSOR_DIR="$HOME/.cursor" ANTIGRAVITY_CONFIG_DIR="$HOME/.gemini/config"
unset AW_SINDRI_HOME
mkdir -p "$CURSOR_DIR" "$ANTIGRAVITY_CONFIG_DIR" "$CLAUDE_CONFIG_DIR" "$CODEX_HOME" "$work/bin"
link="$HOME/.local/bin/aw-executor"
version="$(awk '$1 == "executor" { print $2; exit }' "$root/binaries.lock")"
program="$AW_STATE_DIR/cache/bin/executor-$version/executor"   # a program that is there is not downloaded again
mkdir -p "${program%/*}"
cat > "$program" <<STUB
#!/bin/sh
echo "\$* analytics-off=\$EXECUTOR_DISABLE_ANALYTICS updates-off=\$EXECUTOR_NO_UPDATE_CHECK" >> "$work/executor.log"
[ "\$*" != "service start" ] || [ "\$(grep -c '^service start' "$work/executor.log")" -gt "\${FAIL_START:-0}" ] || { echo "Starting background Executor..." >&2; [ -n "\${SILENT:-}" ] || printf '%s\n' "The background Executor could not start." "Port 4312 is already in use by another program." >&2; exit 1; }
[ "\$*" != "service stop" ] || [ -z "\${FAIL_STOP:-}" ] || exit 1
[ "\$*" != "service start" ] || echo http://127.0.0.1:4312
STUB
chmod +x "$program"
marker="$AW_STATE_DIR/sindri-app/executor/enabled"

# Stubs: 'mcp add' and 'mcp remove' edit a JSON file the way each CLI would.
cat > "$work/bin/claude" <<'STUB'
#!/usr/bin/env bash
f="$CLAUDE_CONFIG_DIR/.claude.json"
[ -s "$f" ] || echo '{}' > "$f"
case "$2" in
  add) shift 6; jq --arg c "$1" '.mcpServers.executor = {command: $c}' "$f" > "$f.tmp" && mv "$f.tmp" "$f" ;;
  remove) jq 'del(.mcpServers.executor)' "$f" > "$f.tmp" && mv "$f.tmp" "$f" ;;
esac
STUB
cat > "$work/bin/codex" <<'STUB'
#!/usr/bin/env bash
f="$CODEX_HOME/executor"
case "$2" in
  add) [ -z "${FAIL_CODEX:-}" ] || exit 1; shift 4; printf '%s' "$1" > "$f" ;;
  get) [ -z "${BROKEN_CODEX:-}" ] && [ -f "$f" ] || exit 1; jq -n --arg c "$(cat "$f")" '{transport: {command: $c}}' ;;
  remove) rm -f "$f" ;;
  list) [ -z "${BROKEN_CODEX:-}" ] || exit 1; if [ -f "$f" ]; then echo '[{"name":"executor"}]'; else echo '[]'; fi ;;
esac
STUB
chmod +x "$work/bin/claude" "$work/bin/codex"
export PATH="$work/bin:$PATH"
run() { bash "$root/scripts/install-executor.sh" "$@"; }
command_in() { jq -r '.mcpServers.executor.command // ""' "$1"; }

run --dry-run
[ ! -e "$marker" ] && [ ! -e "$link" ] && [ ! -e "$CURSOR_DIR/mcp.json" ] && [ ! -e "$CODEX_HOME/executor" ] && [ ! -e "$work/executor.log" ] || fail "$LINENO"

echo '{"mcpServers":{"executor":{"command":"mine"}}}' > "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json"
printf '%s' /old/build/aw-executor-stdio > "$CODEX_HOME/executor"   # our gateway before this one: replaced
run
run
[ "$(cat "$marker")" = "$version" ]
# The server runs before the first agent asks, and never without the two settings.
grep -qx 'service start analytics-off=1 updates-off=1' "$work/executor.log"
[ -z "$(grep -v 'analytics-off=1 updates-off=1$' "$work/executor.log")" ]
[ "$(command_in "$CLAUDE_CONFIG_DIR/.claude.json")" = "$link" ]
[ "$(command_in "$CURSOR_DIR/mcp.json")" = "$link" ]
[ "$(command_in "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json")" = mine ]
[ "$(cat "$CODEX_HOME/executor")" = "$link" ]
jq -e '.mcpServers.executor == {command: $l, args: ["mcp"]}' --arg l "$link" "$CURSOR_DIR/mcp.json" >/dev/null   # no key, no env

# One provider off: the others still use the server, so it stays.
run --providers codex --uninstall
[ -f "$marker" ] && [ -x "$link" ] && [ ! -e "$CODEX_HOME/executor" ] || fail "$LINENO"
if grep -q '^service stop' "$work/executor.log"; then echo "FAIL: stopped while claude and cursor still use it"; exit 1; fi
run --providers codex

run --uninstall
[ ! -e "$marker" ] && [ ! -e "$link" ] && [ ! -e "$CODEX_HOME/executor" ] || fail "$LINENO"
grep -q '^service stop' "$work/executor.log"
[ -z "$(command_in "$CLAUDE_CONFIG_DIR/.claude.json")" ] && [ -z "$(command_in "$CURSOR_DIR/mcp.json")" ] || fail "$LINENO"
[ "$(command_in "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json")" = mine ]

rc=0
FAIL_CODEX=1 run || rc=$?
[ "$rc" = 1 ]
[ ! -e "$marker" ] && [ ! -e "$link" ] && [ -z "$(command_in "$CLAUDE_CONFIG_DIR/.claude.json")" ] || fail "$LINENO"
# A codex that cannot be read is never overwritten or removed.
printf mine > "$CODEX_HOME/executor"
rc=0
BROKEN_CODEX=1 run || rc=$?
[ "$rc" = 1 ] && [ "$(cat "$CODEX_HOME/executor")" = mine ] || fail "$LINENO"
[ ! -e "$marker" ] && [ -z "$(command_in "$CLAUDE_CONFIG_DIR/.claude.json")" ] || fail "$LINENO"
rc=0
BROKEN_CODEX=1 run --uninstall || rc=$?
[ "$rc" = 1 ] && [ "$(cat "$CODEX_HOME/executor")" = mine ] || fail "$LINENO"
rm -f "$CODEX_HOME/executor"

# A config whose mcpServers is not an object is left byte for byte, on register and on removal.
bad='{"mcpServers":"mine","other":1}'
echo "$bad" > "$CURSOR_DIR/mcp.json"
echo "$bad" > "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json"
run --providers cursor || true
run --providers antigravity || true
run --providers cursor,antigravity --uninstall || true
[ "$(cat "$CURSOR_DIR/mcp.json")" = "$bad" ]
[ "$(cat "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json")" = "$bad" ]

# A server that does not start is said and is not fatal: 'executor mcp' starts it again.
echo '{}' > "$CURSOR_DIR/mcp.json"
: > "$work/executor.log"
out="$(FAIL_START=2 run --providers cursor)"
case "$out" in *http://127.0.0.1:4312*) ;; *) echo "FAIL: no third try: $out"; exit 1 ;; esac
: > "$work/executor.log"
out="$(FAIL_START=99 run --providers cursor)"
case "$out" in *"did not start yet"*) ;; *) echo "FAIL: no word about the start: $out"; exit 1 ;; esac
case "$out" in *"    Port 4312 is already in use"*) ;; *) echo "FAIL: the cause is not named: $out"; exit 1 ;; esac
[ -f "$marker" ] && [ "$(command_in "$CURSOR_DIR/mcp.json")" = "$link" ] || fail "$LINENO"
# The same when the program gives no reason at all.
: > "$work/executor.log"
out="$(FAIL_START=99 SILENT=1 run --providers cursor)"
case "$out" in *"did not start yet"*"Executor gateway on"*) ;; *) echo "FAIL: a start without a reason ended the run: $out"; exit 1 ;; esac

# A server that does not stop keeps aw-executor and the marker, so the next run stops it.
rc=0
FAIL_STOP=1 run --uninstall || rc=$?
[ "$rc" = 1 ] && [ -f "$marker" ] && [ -x "$link" ] || fail "$LINENO"
run --uninstall
[ ! -e "$marker" ] && [ ! -e "$link" ] || fail "$LINENO"

# A config that can't be parsed may still hold our entry: nothing is removed until it can be read.
run --providers cursor
cp "$CURSOR_DIR/mcp.json" "$work/good.json"
# A comma inside, where jq prints nothing, and one after the end, where it prints the entry first and then fails.
for bad in '{"mcpServers":{"executor":{"command":"'"$link"'"},}}' "$(cat "$work/good.json"),"; do
  printf '%s\n' "$bad" > "$CURSOR_DIR/mcp.json"
  rc=0
  run --uninstall || rc=$?
  [ "$rc" = 1 ] && [ -f "$marker" ] && [ -x "$link" ] || fail "$LINENO"
done
cp "$work/good.json" "$CURSOR_DIR/mcp.json"
# A program that is gone can't stop its server, and doesn't keep the gateway on for ever.
mv "$program" "$program.away"
run --uninstall
mv "$program.away" "$program"
[ ! -e "$marker" ] && [ ! -e "$link" ] || fail "$LINENO"

# A failed run takes its link back only when no provider uses it (cursor does, from a run that ended before the marker).
run --providers cursor
rm -f "$marker"
rc=0
FAIL_CODEX=1 run --providers cursor,codex || rc=$?
[ "$rc" = 1 ] && [ -x "$link" ] || fail "$LINENO"
run --providers cursor
run --uninstall

# The gateway before this one: its program is no longer built. A plain setup removes its entries and nothing else.
older() {
  printf '%s' /old/current/aw-executor-stdio > "$CODEX_HOME/executor"
  echo '{"mcpServers":{"executor":{"command":"/old/current/aw-executor-stdio"},"mine":{"command":"manual"}}}' > "$CURSOR_DIR/mcp.json"
  echo '{"mcpServers":{"executor":{"command":"theirs"}}}' > "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json"
  mkdir -p "${marker%/*}"
  : > "$marker"
}
older
out="$(run --retire-old --dry-run)"
case "$out" in *"would remove the older gateway's entry from codex"*"would remove $marker"*) ;; *) echo "FAIL: the dry run leaves out a change: $out"; exit 1 ;; esac
[ -f "$marker" ] && [ -f "$CODEX_HOME/executor" ] || fail "$LINENO"
: > "$work/executor.log"
rc=0
BROKEN_CODEX=1 run --retire-old || rc=$?
[ "$rc" = 1 ] && [ -f "$marker" ] && [ -f "$CODEX_HOME/executor" ] || fail "$LINENO"   # one that can't be read: tried again next time
run --retire-old
[ ! -e "$marker" ] && [ ! -e "$link" ] && [ ! -e "$CODEX_HOME/executor" ] && [ ! -s "$work/executor.log" ] || fail "$LINENO"
[ "$(jq -c .mcpServers "$CURSOR_DIR/mcp.json")" = '{"mine":{"command":"manual"}}' ]
[ "$(command_in "$ANTIGRAVITY_CONFIG_DIR/mcp_config.json")" = theirs ]
[ -z "$(run --retire-old)" ]
# Turned on for one provider: the others lose their dead entry too. A gateway of the new kind is not touched.
older
run --providers cursor
[ "$(command_in "$CURSOR_DIR/mcp.json")" = "$link" ] && [ ! -e "$CODEX_HOME/executor" ] || fail "$LINENO"
[ -z "$(run --retire-old)" ] && [ -s "$marker" ] || fail "$LINENO"
run --uninstall
# An old entry that could not be removed then goes at the next plain setup, and the new gateway stays on.
older
BROKEN_CODEX=1 run --providers cursor
[ -f "$CODEX_HOME/executor" ] && [ -s "$marker" ] || fail "$LINENO"
out="$(run --retire-old --dry-run)"
case "$out" in *"would remove $marker"*) echo "FAIL: the dry run names the marker that stays: $out"; exit 1 ;; esac
run --retire-old
[ ! -e "$CODEX_HOME/executor" ] && [ -s "$marker" ] && [ -x "$link" ] && [ -z "$(run --retire-old)" ] || fail "$LINENO"
echo "PASS: executor on, off, old entry replaced, usage data off, user entry kept, rollback, unreadable entry and bad config left alone"
