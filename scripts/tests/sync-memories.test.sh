#!/usr/bin/env bash
# Tests for scripts/sync-memories.sh (Claude memories -> codex, cursor, antigravity) and setup.sh's --with-memory-sync flag.
# Run: bash scripts/tests/sync-memories.test.sh
# Everything runs under a temp HOME; nothing real is read or written.
set -uo pipefail
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$DIR/../.." && pwd)"
SYNC="$ROOT/scripts/sync-memories.sh"
fail=0
check() {
  if [ "$2" == "$3" ]; then echo "ok - $1"; else
    echo "not ok - $1"; echo "  expected: $3"; echo "  actual:   $2"; fail=1
  fi
}
contains() { case "$2" in *"$3"*) echo "ok - $1" ;; *) echo "not ok - $1"; echo "  missing: $3"; echo "  in:      $2"; fail=1 ;; esac; }
lacks() { case "$2" in *"$3"*) echo "not ok - $1"; echo "  unexpected: $3"; fail=1 ;; *) echo "ok - $1" ;; esac; }

unset AW_DRY_RUN AW_META_LANE AW_META_TEAM CLAUDE_CONFIG_DIR AW_MEMORY_SRC_ROOTS AW_MEMORY_DEST CODEX_HOME ANTIGRAVITY_RULES_FILE CURSOR_RULES_DIR
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
export HOME="$WORK/home"; mkdir -p "$HOME"
export AW_STATE_DIR="$HOME/.agentic-workflow"
SRC="$HOME/.claude/projects"
P="$SRC/-Users-bob-acme-web/memory"
mkdir -p "$P" "$SRC/-Users-bob-acme-api/memory" "$SRC/-Users-bob-empty/memory"
cat > "$P/use-bun.md" <<'M'
---
name: use-bun
description: "Run tests with bun, never npm"
metadata:
  type: feedback
---
Body one.
M
printf -- '---\nname: no-desc\n---\nBody.\n' > "$P/no-desc.md"
printf -- '---\nname: long\ndescription: %s\n---\nBody.\n' "$(printf 'x%.0s' $(seq 1 300))" > "$P/long.md"
printf '%s\n' '- [use-bun](use-bun.md) - index line' > "$P/MEMORY.md"
printf -- '---\nname: api-rule\ndescription: API rule\n---\nBody.\n' > "$SRC/-Users-bob-acme-api/memory/api-rule.md"
CODEX="$HOME/.codex/AGENTS.md"; GEMINI="$HOME/.gemini/GEMINI.md"; CURSOR="$HOME/.cursor/rules/aw-memory.mdc"
mkdir -p "$HOME/.codex" "$HOME/.gemini"
printf 'my own codex rules\n' > "$CODEX"
printf 'before\n<!-- aw:voice:start -->\nvoice text\n<!-- aw:voice:end -->\nafter\n' > "$GEMINI"

# --- usage ---
out="$(bash "$SYNC" --bogus 2>&1)"; rc=$?
check "an unknown flag is a usage error" "$rc" "1"
contains "usage names the flag" "$out" "usage: sync-memories.sh"
out="$(bash "$SYNC" --providers claude 2>&1)"; rc=$?
check "claude is refused as a target" "$rc" "1"
out="$(bash "$SYNC" --providers nope 2>&1)"; rc=$?
check "an unknown provider is refused" "$rc" "1"

# --- dry run writes nothing ---
out="$(bash "$SYNC" --dry-run 2>&1)"; rc=$?
check "dry run exits 0" "$rc" "0"
contains "dry run counts 4 memories in 2 projects (MEMORY.md and the empty project skipped)" "$out" "4 memories from 2 project(s)"
check "dry run leaves the mirror absent" "$([ -e "$HOME/.agentic-workflow/memory" ] && echo y || echo n)" "n"
check "dry run leaves cursor's file absent" "$([ -e "$CURSOR" ] && echo y || echo n)" "n"
check "dry run leaves codex as it was" "$(cat "$CODEX")" "my own codex rules"

# --- real run ---
out="$(bash "$SYNC" 2>&1)"; rc=$?
check "run exits 0" "$rc" "0"
M="$HOME/.agentic-workflow/memory"
check "files are mirrored per project" "$(ls "$M/-Users-bob-acme-web" | tr '\n' ' ')" "long.md no-desc.md use-bun.md "
check "MEMORY.md is not mirrored" "$([ -e "$M/-Users-bob-acme-web/MEMORY.md" ] && echo y || echo n)" "n"
check "a mirrored file is byte-identical" "$(cmp -s "$P/use-bun.md" "$M/-Users-bob-acme-web/use-bun.md" && echo same)" "same"
check "codex keeps its own text" "$(head -1 "$CODEX")" "my own codex rules"
contains "codex gets the aw:memory block" "$(cat "$CODEX")" "<!-- aw:memory:start -->"
contains "the index heading names the project and its folder" "$(cat "$CODEX")" "### acme/web (3) - files in $M/-Users-bob-acme-web/"
contains "a memory line is file: description with quotes stripped" "$(cat "$CODEX")" "- use-bun.md: Run tests with bun, never npm"
contains "a memory without a description is just its file" "$(cat "$CODEX")" "- no-desc.md
"
case "$(grep '^- long.md' "$CODEX")" in *"…") echo "ok - a long description ends with an ellipsis" ;; *) echo "not ok - a long description ends with an ellipsis"; fail=1 ;; esac
check "a long description is cut under 170 bytes" "$([ "$(grep '^- long.md' "$CODEX" | LC_ALL=C wc -c)" -lt 170 ] && echo y)" "y"
check "gemini keeps text before and after, and its voice block" "$(grep -c -E '^(before|after|voice text)$' "$GEMINI")" "3"
contains "gemini gets the aw:memory block" "$(cat "$GEMINI")" "<!-- aw:memory:start -->"
contains "cursor's file is alwaysApply" "$(cat "$CURSOR")" "alwaysApply: true"
contains "cursor's file has the index" "$(cat "$CURSOR")" "- use-bun.md: Run tests with bun, never npm"

# --- idempotent, and a removed memory leaves the mirror and the index ---
snap="$(cat "$CODEX" "$GEMINI" "$CURSOR" | cksum)"
bash "$SYNC" > /dev/null 2>&1
check "a second run changes nothing" "$(cat "$CODEX" "$GEMINI" "$CURSOR" | cksum)" "$snap"
check "one aw:memory block after two runs" "$(grep -c 'aw:memory:start' "$CODEX")" "1"
rm "$P/no-desc.md"
bash "$SYNC" > /dev/null 2>&1
check "a deleted memory leaves the mirror" "$([ -e "$M/-Users-bob-acme-web/no-desc.md" ] && echo y || echo n)" "n"
lacks "a deleted memory leaves the index" "$(cat "$CODEX")" "no-desc.md"

# --- --providers picks the targets ---
rm -rf "$HOME/.cursor"; printf 'my own codex rules\n' > "$CODEX"
bash "$SYNC" --providers codex > /dev/null 2>&1
check "--providers codex writes codex" "$(grep -c 'aw:memory:start' "$CODEX")" "1"
check "--providers codex leaves cursor alone" "$([ -e "$CURSOR" ] && echo y || echo n)" "n"

# --- a start marker with no end is left alone ---
printf 'x\n<!-- aw:memory:start -->\nhalf\n' > "$CODEX"
bash "$SYNC" --providers codex > /dev/null 2>&1
check "an unterminated block is left alone" "$(cat "$CODEX")" "$(printf 'x\n<!-- aw:memory:start -->\nhalf')"

# --- no memories ---
out="$(AW_MEMORY_SRC_ROOTS="$WORK/none" bash "$SYNC" 2>&1)"; rc=$?
check "no memories is exit 0" "$rc" "0"
contains "no memories says so" "$out" "no Claude memories found"

# --- AW_MEMORY_SRC_ROOTS: the first root wins for a project ---
R2="$WORK/root2/-Users-bob-acme-web/memory"; mkdir -p "$R2"
printf -- '---\nname: other\ndescription: from root 2\n---\n' > "$R2/other.md"
printf 'my own codex rules\n' > "$CODEX"
AW_MEMORY_SRC_ROOTS="$SRC:$WORK/root2" bash "$SYNC" --providers codex > /dev/null 2>&1
lacks "a project in two roots takes the first root only" "$(cat "$CODEX")" "from root 2"

# --- setup.sh flag ---
out="$(env -u AW_META_LANE -u AW_META_TEAM bash "$ROOT/setup.sh" --providers codex --dry-run 2>&1)"
contains "setup without the flag skips the sync" "$out" "skipped (opt-in: --with-memory-sync)"
out="$(env -u AW_META_LANE -u AW_META_TEAM bash "$ROOT/setup.sh" --providers claude --dry-run --with-memory-sync 2>&1)"
contains "setup with only claude skips: nothing to copy to" "$out" "skipped: no provider besides claude selected"
out="$(env -u AW_META_LANE -u AW_META_TEAM bash "$ROOT/setup.sh" --providers codex --dry-run --with-memory-sync 2>&1)"
contains "setup --with-memory-sync dry-runs the sync for codex" "$out" "[dry-run] would write the aw:memory block"

exit $fail
