#!/usr/bin/env bash
# Tests for scripts/install-clove.sh and setup.sh --no-clove. Run: bash scripts/tests/install-clove.test.sh
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$DIR/../.." && pwd)"
SCRIPT="$ROOT/scripts/install-clove.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
export HOME="$WORK/home"; mkdir -p "$HOME/.claude/skills/clove" "$HOME/.claude/skills/clove-tune" "$HOME/.gemini/config/skills"
unset CLAUDE_DIR ANTIGRAVITY_CONFIG_DIR ANTIGRAVITY_RULES_FILE AW_DRY_RUN AW_DEPS_OS

# Seed GEMINI.md with aw:memory:start to verify placement before memory block.
cat > "$HOME/.gemini/GEMINI.md" <<'EOF'
# Global rules

<!-- aw:memory:start -->
# Memories
<!-- aw:memory:end -->
EOF

LOG="$WORK/clove-calls.log"
BIN="$WORK/bin"; mkdir -p "$BIN"
cat > "$BIN/clove" <<STUB
#!/usr/bin/env bash
if [ "\${1:-}" = "--version" ]; then echo "clove 0.1.48"; exit 0; fi
printf '%s\n' "\$*" >> "$LOG"
exit 0
STUB
chmod +x "$BIN/clove"

# 1. Dry-run writes nothing and calls no subcommands.
out="$(PATH="$BIN:$PATH" bash "$SCRIPT" --dry-run 2>&1)"
check "dry-run: exits 0" "$?" "0"
check "dry-run: mentions shell-init/service/agents" "$(printf '%s' "$out" | grep -c 'clove shell-init --install')" "1"
check "dry-run: did not execute clove setup commands" "$([ -f "$LOG" ] && echo ran || echo none)" "none"
check "dry-run: did not modify GEMINI.md" "$(grep -c '<!-- clove:begin -->' "$HOME/.gemini/GEMINI.md")" "0"

# 2. Live run with stubbed clove on PATH wires shell-init, service, agents, and Antigravity.
out="$(PATH="$BIN:$PATH" bash "$SCRIPT" 2>&1)"
check "live run: exits 0" "$?" "0"
check "live run: ran shell-init --install" "$(grep -cxF 'shell-init --install' "$LOG")" "1"
check "live run: ran service install" "$(grep -cxF 'service install' "$LOG")" "1"
check "live run: ran agents install" "$(grep -cxF 'agents install' "$LOG")" "1"
check "live run: linked clove skill into Antigravity" "$(readlink "$HOME/.gemini/config/skills/clove")" "$HOME/.claude/skills/clove"
check "live run: linked clove-tune skill into Antigravity" "$(readlink "$HOME/.gemini/config/skills/clove-tune")" "$HOME/.claude/skills/clove-tune"
check "live run: added clove block to GEMINI.md" "$(grep -c '<!-- clove:begin -->' "$HOME/.gemini/GEMINI.md")" "1"
clove_line="$(grep -n '<!-- clove:begin -->' "$HOME/.gemini/GEMINI.md" | cut -d: -f1)"
mem_line="$(grep -n '<!-- aw:memory:start -->' "$HOME/.gemini/GEMINI.md" | cut -d: -f1)"
check "live run: clove block placed before aw:memory:start" "$([ "$clove_line" -lt "$mem_line" ] && echo yes || echo no)" "yes"

# The clove block defers to the one worktree rule (#4919): clove new only outside the Sindri profile.
check "live run: clove block keeps clove new for repos that aren't profiled" "$(grep -c 'that are not in the Sindri profile, make worktrees with `clove new <branch> --json`' "$HOME/.gemini/GEMINI.md")" "1"
check "live run: clove block names sindri worktree create for profiled repos" "$(grep -c 'Sindri-profiled repo.*`sindri worktree create <branch> --json`, not `clove new`' "$HOME/.gemini/GEMINI.md")" "1"
check "live run: clove block names AW_SINDRI_DISABLE=1" "$(grep -c 'AW_SINDRI_DISABLE=1' "$HOME/.gemini/GEMINI.md")" "1"

# 3. Second run is idempotent on GEMINI.md.
snap="$(cat "$HOME/.gemini/GEMINI.md")"
PATH="$BIN:$PATH" bash "$SCRIPT" >/dev/null 2>&1
check "re-run: GEMINI.md unchanged" "$([ "$(cat "$HOME/.gemini/GEMINI.md")" = "$snap" ] && echo same || echo changed)" "same"

# 4. Missing clove and missing brew/npm fails open cleanly on Linux.
NO_PM="$WORK/no-pm"; mkdir -p "$NO_PM"
for tool in bash uname dirname mkdir printf grep awk mktemp mv cmp rm; do
  p="$(command -v "$tool" 2>/dev/null || true)"
  [ -n "$p" ] && ln -sf "$p" "$NO_PM/$tool"
done
out="$(env PATH="$NO_PM" AW_DEPS_OS=Linux bash "$SCRIPT" 2>&1)"; rc=$?
check "missing clove + no brew/npm: fail open (exit 0)" "$rc" "0"
check "missing clove + no brew/npm: prints warning" "$(printf '%s' "$out" | grep -c 'WARN: clove:')" "1"

# 5. Missing clove on macOS dry-run mentions brew tap.
out="$(env PATH="$NO_PM" AW_DEPS_OS=Darwin bash "$SCRIPT" --dry-run 2>&1)"; rc=$?
check "missing clove macOS dry-run: exits 0" "$rc" "0"
check "missing clove macOS dry-run: names brew tap" "$(printf '%s' "$out" | grep -c 'pierre-borckmans/tap/clove')" "1"

exit "$fail"
