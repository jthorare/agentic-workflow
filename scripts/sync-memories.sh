#!/usr/bin/env bash
# Copy Claude Code's memories to Codex, Cursor and Antigravity: one-way, rerunnable, idempotent.
#
#   scripts/sync-memories.sh [--dry-run] [--providers codex,cursor,antigravity]
#
# 1. Full files: every <claude projects dir>/<project>/memory/*.md (not MEMORY.md) is mirrored to
#    $AW_MEMORY_DEST/<project>/ (default ~/.agentic-workflow/memory/<project>/). A file Claude deleted is removed from the mirror.
# 2. Index: one `file.md: description` line per memory under a heading per project. The index goes in as the `aw:memory`
#    managed block of ~/.codex/AGENTS.md (codex) and ~/.gemini/GEMINI.md (antigravity), and as the whole file
#    ~/.cursor/rules/aw-memory.mdc (cursor, alwaysApply). A tool reads the full file when a line matches its task, so a session
#    pays for the index (about 5k tokens for 115 memories), not for every memory.
# Text outside the aw:memory markers is never touched. claude is not a target: it is the source.
#
# Opt-in from setup: ./setup.sh --with-memory-sync. Memories can hold work details, so this never runs by default.
# Env: AW_MEMORY_SRC_ROOTS  colon-separated Claude projects dirs (default ${CLAUDE_CONFIG_DIR:-~/.claude}/projects)
#      AW_MEMORY_DEST       the mirror (default $AW_STATE_DIR/memory)
#      CODEX_HOME           codex dir (default ~/.codex);  ANTIGRAVITY_RULES_FILE (default ~/.gemini/GEMINI.md)
#      CURSOR_RULES_DIR     cursor rules dir (default ~/.cursor/rules)
# Exit: 0 done (also when there are no memories), 1 usage error.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
TOOLKIT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
export TOOLKIT_DIR
# shellcheck source=../providers/lib.sh
source "$TOOLKIT_DIR/providers/lib.sh"

PROVIDERS="codex cursor antigravity"
while [ $# -gt 0 ]; do
  case "$1" in
    --dry-run) export AW_DRY_RUN=1; shift ;;
    --providers) PROVIDERS="$(printf '%s' "${2:-}" | tr ',' ' ')"; shift 2 || shift ;;
    --providers=*) PROVIDERS="$(printf '%s' "${1#--providers=}" | tr ',' ' ')"; shift ;;
    *) echo "usage: sync-memories.sh [--dry-run] [--providers codex,cursor,antigravity]" >&2; exit 1 ;;
  esac
done
for _p in $PROVIDERS; do
  case "$_p" in
    codex | cursor | antigravity) ;;
    claude) echo "sync-memories: claude is the source, not a target" >&2; exit 1 ;;
    *) echo "sync-memories: unknown provider '$_p' (expected codex, cursor or antigravity)" >&2; exit 1 ;;
  esac
done

DEST="${AW_MEMORY_DEST:-$AW_STATE_ROOT/memory}"
SRC_ROOTS="${AW_MEMORY_SRC_ROOTS:-${CLAUDE_CONFIG_DIR:-$HOME/.claude}/projects}"
MAX_DESC=150

# The description of one memory: the `description:` line of its frontmatter, quotes stripped, cut at MAX_DESC bytes
# (a cut inside a multi-byte character is dropped by iconv -c) with an ellipsis.
memory_desc() {
  local d
  d="$(awk '
    NR == 1 && $0 != "---" { exit }
    NR > 1 && $0 == "---" { exit }
    /^description:/ { sub(/^description:[ \t]*/, ""); print; exit }
  ' "$1")"
  d="${d#\"}"; d="${d%\"}"; d="${d#\'}"; d="${d%\'}"
  if [ "$(printf '%s' "$d" | LC_ALL=C wc -c | tr -d ' ')" -gt "$MAX_DESC" ]; then
    d="$(printf '%s' "$d" | LC_ALL=C cut -c1-$((MAX_DESC - 3)) | iconv -f UTF-8 -t UTF-8 -c 2> /dev/null)…"
  fi
  printf '%s' "$d"
}

# -Users-tanner-vitalize-web-app -> vitalize/web-app (first dash after the user name becomes a slash); any other slug as is.
project_label() {
  case "$1" in
    -Users-*) printf '%s' "$1" | sed -E 's/^-Users-[^-]+-//; s/-/\//' ;;
    *) printf '%s' "$1" ;;
  esac
}

body="$(mktemp)"
trap 'rm -f "$body"' EXIT
seen=" "
total=0
projects=0
index=""
OLD_IFS="$IFS"
IFS=:
# shellcheck disable=SC2086  # SRC_ROOTS is a colon-separated list
set -- $SRC_ROOTS
IFS="$OLD_IFS"
for root in "$@"; do
  [ -d "$root" ] || continue
  for mem in "$root"/*/memory; do
    [ -d "$mem" ] || continue
    slug="$(basename "$(dirname "$mem")")"
    case "$seen" in *" $slug "*) continue ;; esac   # the first root wins for a project
    files=()
    for f in "$mem"/*.md; do
      [ -f "$f" ] || continue
      [ "$(basename "$f")" = "MEMORY.md" ] || files+=("$f")
    done
    [ "${#files[@]}" -gt 0 ] || continue
    seen="$seen$slug "
    projects=$((projects + 1))
    total=$((total + ${#files[@]}))
    if ! aw_dry; then
      mkdir -p "$DEST/$slug"
      for old in "$DEST/$slug"/*.md; do
        [ -f "$old" ] || continue
        [ -f "$mem/$(basename "$old")" ] && [ "$(basename "$old")" != "MEMORY.md" ] || rm -f "$old"
      done
      for f in "${files[@]}"; do cp -p "$f" "$DEST/$slug/$(basename "$f")"; done
    fi
    index="$index
### $(project_label "$slug") (${#files[@]}) - files in $DEST/$slug/"
    for f in "${files[@]}"; do
      desc="$(memory_desc "$f")"
      if [ -n "$desc" ]; then index="$index
- $(basename "$f"): $desc"; else index="$index
- $(basename "$f")"; fi
    done
  done
done

if [ "$total" -eq 0 ]; then
  echo "sync-memories: no Claude memories found under $SRC_ROOTS (set AW_MEMORY_SRC_ROOTS to the projects dir)"
  exit 0
fi

{
  echo "# Memories from Claude Code (read-only copy)"
  echo
  echo "Notes the user's Claude sessions saved: rules set, corrections, project facts. This is an index. When a line matches the task, read that file (the folder is in the heading) before you act. Most are about one team's repos; ignore a line that names another repo. Do not edit these files; \`$TOOLKIT_DIR/scripts/sync-memories.sh\` regenerates them from Claude's memory."
  printf '%s\n' "$index"
} > "$body"

echo "sync-memories: $total memories from $projects project(s); index $(wc -c < "$body" | tr -d ' ') bytes; files mirrored to $DEST"
for p in $PROVIDERS; do
  case "$p" in
    codex) aw_write_managed_block "${CODEX_HOME:-$HOME/.codex}/AGENTS.md" memory "$body" && echo "  codex: aw:memory block in ${CODEX_HOME:-$HOME/.codex}/AGENTS.md" ;;
    antigravity) aw_write_managed_block "${ANTIGRAVITY_RULES_FILE:-$HOME/.gemini/GEMINI.md}" memory "$body" && echo "  antigravity: aw:memory block in ${ANTIGRAVITY_RULES_FILE:-$HOME/.gemini/GEMINI.md}" ;;
    cursor)
      rules="${CURSOR_RULES_DIR:-$HOME/.cursor/rules}/aw-memory.mdc"
      if aw_dry; then
        echo "  [dry-run] would write $rules"
      else
        mkdir -p "$(dirname "$rules")"
        tmp="$(mktemp)"
        { printf -- '---\ndescription: Index of Claude Code memories (read the linked file when one matches)\nalwaysApply: true\n---\n\n'; cat "$body"; } > "$tmp"
        if [ -f "$rules" ] && cmp -s "$tmp" "$rules"; then echo "  cursor: $rules up to date"; elif aw_write_config "$rules" "$tmp"; then echo "  cursor: wrote $rules"; else AW_CONFIG_REFUSED=1; fi
        rm -f "$tmp"
      fi ;;
  esac
done
[ "${AW_CONFIG_REFUSED:-0}" = 0 ] || exit 1
