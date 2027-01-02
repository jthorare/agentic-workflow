#!/usr/bin/env bash
# Copy Claude Code's memories to Codex, Cursor and Antigravity: one-way, rerunnable, idempotent.
#
#   scripts/sync-memories.sh [--dry-run] [--providers codex,cursor,antigravity] [--pointer-budget <bytes>] [--compact-claude-memory]
#
# 1. Full files: every <claude projects dir>/<project>/memory/*.md (not MEMORY.md) is mirrored to
#    $AW_MEMORY_DEST/<project>/ (default ~/.agentic-workflow/memory/<project>/). A file Claude deleted is removed from the mirror.
# 2. Index: one `file.md: description` line per memory under a heading per project. The index goes in as the `aw:memory`
#    managed block of ~/.codex/AGENTS.md (codex) and ~/.gemini/GEMINI.md (antigravity), and as the whole file
#    ~/.cursor/rules/aw-memory.mdc (cursor, alwaysApply). A tool reads the full file when a line matches its task.
#    The index is at most --pointer-budget bytes (default 2048, at least 1024), because every session loads it: descriptions get
#    shorter until it fits, and when even the file names don't fit it lists only the projects and their folders.
# 3. --compact-claude-memory: a project's MEMORY.md over the budget becomes a pointer index of its topic files. Without
#    --providers this is the only step, so nothing is copied to another tool. The old file is kept as MEMORY.md.aw-bak.<epoch>.
#    Text that no topic file holds goes to legacy-notes-<date>.md first. A file within the budget is left alone, so a rerun does
#    nothing. With --dry-run it prints the diff.
# Text outside the aw:memory markers is never touched. claude is not a target: it is the source.
#
# Opt-in from setup: ./setup.sh --with-memory-sync. Memories can hold work details, so this never runs by default.
# Env: AW_MEMORY_SRC_ROOTS  colon-separated Claude projects dirs (default ${CLAUDE_CONFIG_DIR:-~/.claude}/projects)
#      AW_MEMORY_DEST       the mirror (default $AW_STATE_DIR/memory)
#      CODEX_HOME           codex dir (default ~/.codex);  ANTIGRAVITY_RULES_FILE (default ~/.gemini/GEMINI.md)
#      CURSOR_RULES_DIR     cursor rules dir (default ~/.cursor/rules)
# Exit: 0 done (also when there are no memories), 1 usage error or a file that could not be written.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
TOOLKIT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
export TOOLKIT_DIR
# shellcheck source=../providers/lib.sh
source "$TOOLKIT_DIR/providers/lib.sh"

PROVIDERS="codex cursor antigravity"
POINTER_BUDGET=2048
COMPACT=0
providers_set=0
while [ $# -gt 0 ]; do
  case "$1" in
    --dry-run) export AW_DRY_RUN=1; shift ;;
    --providers) PROVIDERS="$(printf '%s' "${2:-}" | tr ',' ' ')"; providers_set=1; shift 2 || shift ;;
    --providers=*) PROVIDERS="$(printf '%s' "${1#--providers=}" | tr ',' ' ')"; providers_set=1; shift ;;
    --pointer-budget) POINTER_BUDGET="${2:-}"; shift 2 || shift ;;
    --pointer-budget=*) POINTER_BUDGET="${1#--pointer-budget=}"; shift ;;
    --compact-claude-memory) COMPACT=1; shift ;;
    *) echo "usage: sync-memories.sh [--dry-run] [--providers codex,cursor,antigravity] [--pointer-budget <bytes>] [--compact-claude-memory]" >&2; exit 1 ;;
  esac
done
case "$POINTER_BUDGET" in
  '' | *[!0-9]* | ????????*) echo "sync-memories: --pointer-budget needs a number of bytes, got '$POINTER_BUDGET'" >&2; exit 1 ;;
esac
[ "$POINTER_BUDGET" -ge 1024 ] || { echo "sync-memories: --pointer-budget is at least 1024 bytes, got $POINTER_BUDGET" >&2; exit 1; }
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

# short(text, cap), for the awk programs below: the text cut to cap bytes with an ellipsis. LC_ALL=C makes length() count
# bytes. A cut drops the last character whole, so the text stays valid UTF-8.
AWK_SHORT='function short(d, cap) {
  if (length(d) <= cap) return d
  if (cap < 4) return ""
  d = substr(d, 1, cap - 3); sub(/[\200-\277]+$/, "", d); sub(/[\300-\377]$/, "", d)
  return d "…"
}'

# One "F<tab>file name<tab>description" line per memory file, in the given order. The description is the `description:` line of
# the frontmatter, quotes stripped, at most MAX_DESC bytes. One awk reads every file: a project can have hundreds.
memory_entries() {
  LC_ALL=C awk -v max="$MAX_DESC" "$AWK_SHORT"'
    FNR == 1 { inside = ($0 == "---"); next }
    !inside { next }
    $0 == "---" { inside = 0; next }
    /^description:/ {
      sub(/^description:[ \t]*/, ""); gsub(/\t/, " ")
      sub(/^"/, ""); sub(/"$/, ""); sub(/^\047/, ""); sub(/\047$/, "")
      desc[FILENAME] = short($0, max); inside = 0
    }
    END { for (i = 1; i < ARGC; i++) { name = ARGV[i]; sub(/^.*\//, "", name); printf "F\t%s\t%s\n", name, desc[ARGV[i]] } }
  ' "$@"
}

# -Users-tanner-vitalize-web-app -> vitalize/web-app (first dash after the user name becomes a slash); any other slug as is.
project_label() {
  case "$1" in
    -Users-*) printf '%s' "$1" | sed -E 's/^-Users-[^-]+-//; s/-/\//' ;;
    *) printf '%s' "$1" ;;
  esac
}

bytes_of() { wc -c < "$1" | tr -d ' '; }

# Print the file <head>, then the entries on stdin, in at most POINTER_BUDGET bytes. An entry is "H<tab>heading" or
# "F<tab>file<tab>description". Descriptions get shorter until all entries fit. When the names alone don't fit, the headings
# are printed without files; a list without headings prints the entries that fit, in order. <mark> starts the "not listed" line.
render_index() {
  LC_ALL=C awk -F '\t' -v budget="$POINTER_BUDGET" -v head="$1" -v mark="${2:-}" "$AWK_SHORT"'
    function entry(i, cap,   d) {
      if (kind[i] == "H") return "\n### " name[i] "\n"
      d = short(desc[i], cap)
      return "- " name[i] (d == "" ? "" : ": " d) "\n"
    }
    BEGIN { while ((getline line < head) > 0) top = top line "\n" }
    { n++; kind[n] = $1; name[n] = $2; desc[n] = $3; if ($1 == "H") headings++; else files++ }
    END {
      printf "%s", top
      caps = split("200 120 90 60 40 0", cap, " ")
      for (c = 1; c <= caps; c++) {
        size = length(top)
        for (i = 1; i <= n; i++) size += length(entry(i, cap[c]))
        if (size <= budget) { for (i = 1; i <= n; i++) printf "%s", entry(i, cap[c]); exit }
      }
      want = headings ? "H" : "F"; left = headings ? headings : files
      room = budget - length(top) - length(mark) - 40
      for (i = 1; i <= n; i++) {
        if (kind[i] != want) continue
        line = entry(i, 60)
        if (length(line) > room) break
        printf "%s", line; room -= length(line); left--
      }
      if (left > 0) printf "%s%d more %s not listed.\n", mark, left, (headings ? "projects" : "files")
    }'
}

# The lines of MEMORY.md <file> that no topic file holds. <names> lists the topic files, a "+" in front of one that has a
# description. Left out: headings with nothing kept under them, the pointer lines this script wrote, and bullets that only
# point at topic files. A bullet counts as prose when it names a missing file, when its own text is longer than a description
# (MAX_DESC), or when its file has no description to take its place.
unindexed_prose() {
  LC_ALL=C awk -v names="$2" -v mark="$POINTER_MARK" -v max="$MAX_DESC" '
    function is_pointer(line,   hits, f, described) {
      if (line !~ /^[ \t]*[-*] /) return 0
      sub(/^[ \t]*[-*] +/, "", line); described = 1
      while (match(line, /\[[^]]*\]\([^)]*\.md\)/)) {
        f = substr(line, RSTART, RLENGTH); line = substr(line, 1, RSTART - 1) substr(line, RSTART + RLENGTH)
        sub(/^.*\]\((\.\/)?/, "", f); sub(/\)$/, "", f)
        if (!(f in known)) return 0
        hits++; if (!known[f]) described = 0
      }
      if (!hits && match(line, /^[^ ]*\.md/)) {
        f = substr(line, 1, RLENGTH); line = substr(line, RLENGTH + 1)
        if (!(f in known)) return 0
        hits++; described = known[f]
      }
      gsub(/[ \t;]/, " ", line); sub(/^ +/, "", line); sub(/ +$/, "", line)
      return hits && (line == "" || (described && length(line) <= max + 10))
    }
    function keep(line,   k) {
      if (gap && kept) print ""
      gap = 0; kept = 1
      for (k = 1; k <= 6; k++) if (k in heading) { print heading[k]; delete heading[k] }
      print line
    }
    BEGIN { while ((getline f < names) > 0) { if (substr(f, 1, 1) == "+") known[substr(f, 2)] = 1; else known[f] = 0 } }
    /^[ \t]*```/ { fence = !fence; keep($0); next }
    fence { keep($0); next }
    /^[ \t]*$/ { gap = 1; next }
    index($0, mark) == 1 { next }
    /^#+ / { match($0, /^#+/); level = RLENGTH; for (k = level; k <= 6; k++) delete heading[k]; heading[level] = $0; next }
    !is_pointer($0) { keep($0) }
  ' "$1"
}

# Rewrite <memory dir>/MEMORY.md as a pointer index when it is over the budget. Usage: compact_memory <memory dir> <label>
compact_memory() {
  local mem="$1" label="$2" file="$1/MEMORY.md" old="$work/old" new="$work/new" notes="$work/notes" before f legacy="" n=1 stamp topics topic_files
  topic_files=()
  before="$(bytes_of "$file")"
  if [ "$before" -le "$POINTER_BUDGET" ]; then echo "  $label: MEMORY.md $before bytes, left alone"; return 0; fi
  cat "$file" > "$old"
  # Newest first: when not every file fits, the recent ones are listed.
  # shellcheck disable=SC2012  # sorted by time; a memory file name has no newline
  while IFS= read -r f; do
    [ "$f" = "$file" ] || topic_files+=("$f")
  done < <(ls -t "$mem"/*.md)
  : > "$work/entries"
  [ "${#topic_files[@]}" -eq 0 ] || memory_entries "${topic_files[@]}" > "$work/entries"
  awk -F '\t' '{ print ($3 == "" ? "" : "+") $2 }' "$work/entries" > "$work/names"
  unindexed_prose "$old" "$work/names" > "$work/prose"
  if [ -s "$work/prose" ]; then
    legacy="legacy-notes-$(date +%Y-%m-%d)"
    while [ -e "$mem/$legacy.md" ]; do n=$((n + 1)); legacy="legacy-notes-$(date +%Y-%m-%d)-$n"; done
    # The description names the headings, or the first line when there are none, so a later session can match it to a task.
    topics="$(awk '/^#+ / { sub(/^#+ +/, ""); all = all sep $0; sep = "; " } NR == 1 { first = $0 } END { print (all == "" ? first : all) }' "$work/prose" | tr -d '"\\' | tr '\t' ' ')"
    {
      printf -- '---\nname: %s\ndescription: "Old MEMORY.md notes: %s"\nmetadata:\n  type: reference\n---\n\n' "$legacy" "$topics"
      cat "$work/prose"
    } > "$notes"
    { memory_entries "$notes" | sed "s/notes/$legacy.md/"; cat "$work/entries"; } > "$work/entries2"
    mv "$work/entries2" "$work/entries"
  fi
  echo "${POINTER_MARK}One line per memory file in this folder. Open the file when its line matches the task. To search every file: grep '^description:' *.md" > "$work/head"
  render_index "$work/head" "$POINTER_MARK" < "$work/entries" > "$new"
  if aw_dry; then
    echo "  [dry-run] $label: would cut MEMORY.md from $before to $(bytes_of "$new") bytes"
    diff -u -L "$file" -L "$file (new)" "$old" "$new" || true
    [ -z "$legacy" ] || diff -u -L /dev/null -L "$mem/$legacy.md" /dev/null "$notes" || true
    return 0
  fi
  stamp="$(date +%s)"
  while [ -e "$file.aw-bak.$stamp" ]; do stamp=$((stamp + 1)); done
  cp -p "$file" "$file.aw-bak.$stamp" || return 1
  if ! cmp -s "$old" "$file"; then
    rm -f "$file.aw-bak.$stamp"
    echo "  $label: a session changed MEMORY.md during this run; left it alone. Run it again" >&2
    return 1
  fi
  if [ -n "$legacy" ]; then aw_write_config "$mem/$legacy.md" "$notes" || return 1; fi
  aw_write_config "$file" "$new" || return 1
  echo "  $label: MEMORY.md $before -> $(bytes_of "$new") bytes (old file: $file.aw-bak.$stamp${legacy:+; other text: $legacy.md})"
}

POINTER_MARK="<!-- aw:memory-pointer --> "
work="$(mktemp -d)"
body="$work/body"
trap 'rm -f "$work"/*; rmdir "$work"' EXIT
seen=" "
total=0
projects=0
: > "$work/index"
OLD_IFS="$IFS"
IFS=:
# shellcheck disable=SC2086  # SRC_ROOTS is a colon-separated list
set -- $SRC_ROOTS
IFS="$OLD_IFS"

# Each project's MEMORY.md, which Claude loads at the start of every session.
echo "sync-memories: MEMORY.md sizes (budget $POINTER_BUDGET bytes)"
for root in "$@"; do
  for mem in "$root"/*/memory; do
    [ -f "$mem/MEMORY.md" ] || continue
    label="$(project_label "$(basename "$(dirname "$mem")")")"
    size="$(bytes_of "$mem/MEMORY.md")"
    if [ "$COMPACT" = 1 ]; then
      compact_memory "$mem" "$label" || config_refused=1
    elif [ "$size" -gt "$POINTER_BUDGET" ]; then
      echo "  $label: MEMORY.md $size bytes, over the budget. Preview a cut: $TOOLKIT_DIR/scripts/sync-memories.sh --compact-claude-memory --dry-run"
    else
      echo "  $label: MEMORY.md $size bytes"
    fi
  done
done
if [ "$COMPACT" = 1 ] && [ "$providers_set" = 0 ]; then exit "${config_refused:-0}"; fi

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
    printf 'H\t%s\n' "$(project_label "$slug") (${#files[@]}) - files in $DEST/$slug/" >> "$work/index"
    memory_entries "${files[@]}" >> "$work/index"
  done
done

if [ "$total" -eq 0 ]; then
  echo "sync-memories: no Claude memories found under $SRC_ROOTS (set AW_MEMORY_SRC_ROOTS to the projects dir)"
  exit 0
fi

{
  echo "# Memories from Claude Code (read-only copy)"
  echo
  echo "Notes the user's Claude sessions saved: rules set, corrections, project facts. This is an index. When a line matches the task, read that file (the folder is in the heading) before you act. A heading without files: search its folder with \`grep '^description:' *.md\`. Ignore a project that is not yours. Do not edit these files; \`$TOOLKIT_DIR/scripts/sync-memories.sh\` regenerates them."
} > "$work/head"
render_index "$work/head" < "$work/index" > "$body"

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
        if [ -f "$rules" ] && cmp -s "$tmp" "$rules"; then echo "  cursor: $rules up to date"; elif aw_write_config "$rules" "$tmp"; then echo "  cursor: wrote $rules"; else config_refused=1; fi
        rm -f "$tmp"
      fi ;;
  esac
done
[ "${config_refused:-0}" = 0 ] || exit 1
