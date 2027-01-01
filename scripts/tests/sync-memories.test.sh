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

# --- --compact-claude-memory: MEMORY.md over the budget becomes a pointer index ---
C="$WORK/compact/-Users-bob-acme-web/memory"; mkdir -p "$C"
for i in 01 02 03 04 05 06 07 08 09 10 11 12; do
  printf -- '---\nname: topic-%s\ndescription: "Rule %s, naïve café déjà vu, %s"\n---\nBody.\n' "$i" "$i" "$(printf 'é%.0s' $(seq 1 60))" > "$C/topic-$i.md"
done
printf 'No frontmatter.\n' > "$C/plain.md"
{
  echo "# Memory"
  echo "- [Topic 01](topic-01.md) — short hook"
  echo "- [Two](topic-02.md) ; [Three](./topic-03.md)"
  echo "- [Gone](gone.md) — a fact whose file is missing"
  echo "- [Plain](plain.md) — the only description of plain"
  echo "- [Topic 04](topic-04.md) — $(printf 'long inline fact %.0s' $(seq 1 20))"
  echo "## Empty section"
  echo "- [Topic 05](topic-05.md) — hook five"
  echo "## Deploy facts"
  echo
  echo "First paragraph."
  echo
  echo
  echo '```'
  echo "# a comment in a fence"
  echo '```'
  for i in $(seq 1 300); do echo "Deploy fact $i: the staging box restarts at $i minutes past the hour."; done
} > "$C/MEMORY.md"
cp "$C/MEMORY.md" "$WORK/original.md"
compact() { AW_MEMORY_SRC_ROOTS="$WORK/compact" bash "$SYNC" --compact-claude-memory "$@" 2>&1; }
files_sum() { (cd "$C" && for f in *; do echo "$f"; cat "$f"; done | cksum); }
size_of() { wc -c < "$1" | tr -d ' '; }
mirror_before="$(find "$M" -type f | sort | cksum)"
check "the fixture is about 20 KB" "$([ "$(size_of "$C/MEMORY.md")" -gt 18000 ] && echo y)" "y"

# sync_memories_dry_run_shows_diff_no_writes
snap="$(files_sum)"
out="$(compact --dry-run)"; rc=$?
check "a compact dry run exits 0" "$rc" "0"
contains "a compact dry run prints a unified diff" "$out" "--- $C/MEMORY.md
+++ $C/MEMORY.md (new)
@@"
contains "the diff shows the notes file too" "$out" "+Deploy fact 300: the staging box"
check "a compact dry run leaves every file as it was" "$(files_sum)" "$snap"

# sync_memories_pointer_under_2kb
printf 'my own codex rules\n' > "$CODEX"
out="$(compact)"; rc=$?
check "compact exits 0" "$rc" "0"
check "MEMORY.md is at most 2048 bytes" "$([ "$(size_of "$C/MEMORY.md")" -le 2048 ] && echo y)" "y"
contains "the run logs the bytes before and after" "$out" "MEMORY.md $(size_of "$WORK/original.md") -> $(size_of "$C/MEMORY.md") bytes"
check "one backup holds the old file" "$(cmp -s "$WORK/original.md" "$C"/MEMORY.md.aw-bak.* && echo same)" "same"
L="$(ls "$C"/legacy-notes-*.md)"
check "the prose is kept, every line" "$(grep -c '^Deploy fact' "$L")" "300"
contains "a kept line keeps its heading" "$(cat "$L")" "## Deploy facts
First paragraph.

\`\`\`
# a comment in a fence
\`\`\`
Deploy fact 1:"
contains "a bullet to a missing file is kept" "$(cat "$L")" "a fact whose file is missing"
contains "the only description of a file is kept" "$(cat "$L")" "the only description of plain"
contains "a long inline fact is kept" "$(cat "$L")" "long inline fact"
lacks "a bullet that only points at a topic file is not kept" "$(cat "$L")" "short hook"
lacks "a heading with only pointers is not kept" "$(cat "$L")" "Empty section"
contains "the notes file's description names its headings" "$(sed -n 3p "$L")" "Deploy facts"
contains "the pointer index lists the notes file" "$(cat "$C/MEMORY.md")" "- $(basename "$L"): Old MEMORY.md notes:"
check "the pointer index lists every topic file" "$(grep -c '^- topic-[0-9]*\.md: Rule' "$C/MEMORY.md")" "12"
check "cut descriptions are valid UTF-8" "$(iconv -f UTF-8 -t UTF-8 < "$C/MEMORY.md" 2> /dev/null | cmp -s - "$C/MEMORY.md" && echo y)" "y"
check "compact alone copies nothing to codex" "$(cat "$CODEX")" "my own codex rules"
check "compact alone leaves the mirror as it was" "$(find "$M" -type f | sort | cksum)" "$mirror_before"

# sync_memories_idempotent_rerun
snap="$(files_sum)"
compact > /dev/null
check "a second compact changes nothing and makes no second backup" "$(files_sum)" "$snap"

# A cut file that grows again is cut again, and its own pointer lines are not notes.
for i in $(seq 1 12); do echo "- [Topic $i again](topic-01.md) — $(printf 'x%.0s' $(seq 1 120))" >> "$C/MEMORY.md"; done
compact > /dev/null
check "a grown index is cut again" "$([ "$(size_of "$C/MEMORY.md")" -le 2048 ] && echo y)" "y"
check "pointer lines make no second notes file" "$(ls "$C"/legacy-notes-*.md | wc -l | tr -d ' ')" "1"

# More files than the budget can name.
for i in $(seq 100 299); do printf -- '---\ndescription: Extra %s\n---\n' "$i" > "$C/extra-topic-$i.md"; done
printf 'x%.0s' $(seq 1 3000) >> "$C/MEMORY.md"
compact > /dev/null
check "200 more files still fit the budget" "$([ "$(size_of "$C/MEMORY.md")" -le 2048 ] && echo y)" "y"
contains "the index says how many files it leaves out" "$(tail -1 "$C/MEMORY.md")" "more files not listed."
contains "the index says how to find them" "$(head -1 "$C/MEMORY.md")" "grep '^description:' *.md"

# --- the index the other tools load keeps to the budget ---
block() { sed -n '/aw:memory:start/,/aw:memory:end/p' "$CODEX" | sed '1d;$d'; }
AW_MEMORY_SRC_ROOTS="$WORK/compact" bash "$SYNC" --providers codex > /dev/null 2>&1
check "the aw:memory block is at most 2048 bytes" "$([ "$(block | wc -c)" -le 2048 ] && echo y)" "y"
contains "a block too small for the files names the project's folder" "$(block)" "files in $M/-Users-bob-acme-web/"
AW_MEMORY_SRC_ROOTS="$WORK/compact" bash "$SYNC" --providers codex --pointer-budget 60000 > /dev/null 2>&1
contains "--pointer-budget raises the limit" "$(block)" "- extra-topic-299.md: Extra 299"
for bad in abc 100 ''; do
  bash "$SYNC" --pointer-budget "$bad" > /dev/null 2>&1; rc=$?
  check "--pointer-budget '$bad' is a usage error" "$rc" "1"
done

# --- setup.sh flag --- (three separate dry runs, which write nothing, so they run at the same time)
setup_dry() { env -u AW_META_LANE -u AW_META_TEAM bash "$ROOT/setup.sh" --dry-run --providers "$@" 2>&1; }
setup_dry codex > "$WORK/setup-off" &
setup_dry claude --with-memory-sync > "$WORK/setup-claude" &
setup_dry codex --with-memory-sync > "$WORK/setup-codex" &
wait
contains "setup without the flag skips the sync" "$(cat "$WORK/setup-off")" "skipped (opt-in: --with-memory-sync)"
contains "setup with only claude skips: nothing to copy to" "$(cat "$WORK/setup-claude")" "skipped: no provider besides claude selected"
contains "setup --with-memory-sync dry-runs the sync for codex" "$(cat "$WORK/setup-codex")" "[dry-run] would write the aw:memory block"
contains "setup --with-memory-sync prints each MEMORY.md size" "$(cat "$WORK/setup-codex")" "acme/web: MEMORY.md $(size_of "$P/MEMORY.md") bytes"

exit $fail
