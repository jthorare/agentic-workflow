#!/usr/bin/env bash
# collect-rules.sh: bundle the repo rules that cover a PR's changed files, read from the trusted base commit.
#
# Usage: collect-rules.sh --base SHA --diffstat FILE --out FILE [--max-bytes N]
#   --base      the merge base (prepare-diff.sh prints base_sha). Rules come from this commit, never the working tree,
#               so a PR can't weaken the rules its own review reads.
#   --diffstat  `git diff --numstat` of the reviewed diff; the changed-line counts rank the rule files
#   --out       the bundle to write (N-rules.md); left empty when no rule covers a changed file
#   --max-bytes cap on the bundle's rule text (default 40960); what is cut is listed under "Not included"
#
# Rule files, per changed path:
#   1. every AGENTS.md (or CLAUDE.md where a directory has no AGENTS.md) from the file's directory up to the root
#   2. every .agents/rules/*.md whose `globs:` list matches the path, or that says `alwaysApply: true`
# Order in the bundle, which is also the order the cap is spent in:
#   1. nested AGENTS.md files and glob-matched rules, most changed lines covered first
#   2. the root AGENTS.md (or CLAUDE.md)
#   3. always-apply rules, smallest first: they cover every diff, so the lines covered say nothing about them
# The root file always has a place (#4992): half of the cap is held for it, or its own size when that is less. When it
# is over what is left, its headed sections are printed in file order, each one that still fits, and the cut ones are
# listed by line range and heading. Any other file is printed whole or listed by path. A rule that does not fit beside
# the hold is tried again once the root file is placed: what the root file left of its hold is free then (#5034).
# Each file is printed with numbered lines ("12| text"), so a reviewer cites a rule as path:line. Rule files the PR
# itself edits are listed at the end as data, not as rules.
# Prints key=value lines: rules_out, rule_files, included, overflow, root_sections_cut, pr_rule_edits.
# Exit: 0 ok, 1 a rule file could not be read at the base (no bundle is better than one that silently misses a rule),
# 2 usage or a base that does not resolve.
# Every rule file is read into a temp file whole before anything parses it. No reader may stop early on a pipe fed by
# `git show`: git then gets SIGPIPE on a file over the pipe buffer, and bash 3.2 dropped the rules after it with exit 0.
# Runs on bash 3.2 (macOS): no associative arrays, no mapfile.
set -euo pipefail

die() { echo "collect-rules: $*" >&2; exit 2; }
unreadable() { echo "collect-rules: can't read $1 at $BASE" >&2; exit 1; }

BASE="" STAT="" OUTF="" MAX=40960
while [ $# -gt 0 ]; do
  case "$1" in
    --base) BASE="${2:-}"; shift 2 ;;
    --diffstat) STAT="${2:-}"; shift 2 ;;
    --out) OUTF="${2:-}"; shift 2 ;;
    --max-bytes) MAX="${2:-}"; shift 2 ;;
    *) die "unknown argument: $1" ;;
  esac
done
[ -n "$BASE" ] && [ -f "$STAT" ] && [ -n "$OUTF" ] || die "need --base, --diffstat FILE and --out FILE"
case "$MAX" in ''|*[!0-9]*) die "--max-bytes wants a number: $MAX" ;; esac
git rev-parse --verify -q "$BASE^{commit}" >/dev/null || die "base does not resolve: $BASE"

TMP="$(mktemp -d "${TMPDIR:-/tmp}/aw-collect-rules.XXXXXX")"
trap 'rm -r -f -- "$TMP"' EXIT
TAB="$(printf '\t')" C1="$(printf '\001')" C2="$(printf '\002')"

exists_at_base() { git cat-file -e "$BASE:$1" 2>/dev/null; }
bytes() { wc -c < "$1" | tr -d ' '; }

# Print a blob at the base; a symlink (CLAUDE.md -> AGENTS.md, .claude/CLAUDE.md -> ../AGENTS.md) is followed once,
# from its own directory: "." and ".." in the target are resolved here, since `git show` takes only a plain path.
# A target that is absolute or that climbs out of the repo is not read.
show_at_base() {
  local p="$1" mode target dir
  mode="$(git ls-tree "$BASE" -- "$p" | awk '{print $1}')"
  if [ "$mode" = 120000 ]; then
    target="$(git show "$BASE:$p" 2>/dev/null)" || return 1
    case "$target" in /*) return 1 ;; esac
    dir="$(dirname "$p")"; [ "$dir" = . ] && dir="" || dir="$dir/"
    p="$(printf '%s%s\n' "$dir" "$target" | awk -F/ '{
      n = 0
      for (i = 1; i <= NF; i++) {
        if ($i == "" || $i == ".") continue
        if ($i == "..") { if (n == 0) exit 1; n--; continue }
        seg[++n] = $i
      }
      for (i = 1; i <= n; i++) printf "%s%s", (i > 1 ? "/" : ""), seg[i]
    }')" || return 1
  fi
  git show "$BASE:$p" 2>/dev/null
}

# Turn one rule glob into an anchored ERE: ** spans directories, * and ? stay inside one segment.
glob_to_re() {
  printf '%s' "$1" | sed -E "s/[].[^\$+(){}|\\\\]/\\\\&/g; s#\\*\\*/#$C1#g; s#\\*\\*#$C2#g; s#\\*#[^/]*#g; s#\\?#[^/]#g; s#$C1#(.*/)?#g; s#$C2#.*#g; s#^#^#; s#\$#\$#"
}

# One line per rule and glob at the base: "A <file>" for an always-apply rule, "G <file> <regex>" per glob.
# The loops read files, not pipes, so they run in this shell and a failed read stops the script.
git ls-tree -r --name-only "$BASE" -- .agents/rules > "$TMP/tree" || die "can't list .agents/rules at $BASE"
{ grep -E '\.md$' "$TMP/tree" || true; } > "$TMP/rule-files"
: > "$TMP/rules"
while IFS= read -r rf; do
  show_at_base "$rf" > "$TMP/rule.raw" || unreadable "$rf"
  awk 'NR == 1 && /^---/ { fm = 1; next } fm && /^---/ { fm = 0 } fm { print }' "$TMP/rule.raw" > "$TMP/rule.fm"
  if grep -Eq '^alwaysApply:[[:space:]]*true' "$TMP/rule.fm"; then
    printf 'A\t%s\t-\n' "$rf" >> "$TMP/rules"
  else
    awk '/^globs:/ { on = 1; next } on && /^[^ \t-]/ { on = 0 } on && /^[ \t]*-/ { sub(/^[ \t]*-[ \t]*/, ""); gsub(/["\047]/, ""); print }' \
      "$TMP/rule.fm" > "$TMP/rule.globs"
    while IFS= read -r g; do
      [ -n "$g" ] || continue
      printf 'G\t%s\t%s\n' "$rf" "$(glob_to_re "$g")" >> "$TMP/rules"
    done < "$TMP/rule.globs"
  fi
done < "$TMP/rule-files"

# One line per (changed path, rule file that covers it): kind, changed lines, file. Kinds: R the root AGENTS.md or
# CLAUDE.md, N a nested one, G a glob-matched rule, A an always-apply rule.
: > "$TMP/hits"
: > "$TMP/edits"
while IFS="$TAB" read -r add del path; do
  [ -n "${path:-}" ] || continue
  path="$(printf '%s' "$path" | sed -E 's/\{[^{}]* => ([^{}]*)\}/\1/; s/.* => //; s#//#/#g')"
  [ "$add" = - ] && add=0
  [ "$del" = - ] && del=0
  n=$((add + del))
  case "$path" in AGENTS.md|*/AGENTS.md|CLAUDE.md|*/CLAUDE.md|.agents/rules/*) printf '%s\n' "$path" >> "$TMP/edits" ;; esac
  dir="$(dirname "$path")"
  while :; do
    [ "$dir" = . ] && prefix="" || prefix="$dir/"
    [ -z "$prefix" ] && kind=R || kind=N
    if exists_at_base "${prefix}AGENTS.md"; then
      printf '%s\t%s\t%s\n' "$kind" "$n" "${prefix}AGENTS.md" >> "$TMP/hits"
    elif exists_at_base "${prefix}CLAUDE.md"; then
      printf '%s\t%s\t%s\n' "$kind" "$n" "${prefix}CLAUDE.md" >> "$TMP/hits"
    fi
    [ "$dir" = . ] && break
    dir="$(dirname "$dir")"
  done
  last=""
  while IFS="$TAB" read -r kind rf re; do
    [ "$rf" = "$last" ] && continue   # a rule counts a path once, however many of its globs match
    if [ "$kind" = A ] || [[ "$path" =~ $re ]]; then
      last="$rf"
      printf '%s\t%s\t%s\n' "$kind" "$n" "$rf" >> "$TMP/hits"
    fi
  done < "$TMP/rules"
done < "$STAT"

# Sum the changed lines per rule file: "kind <file> <lines>", in first-seen order.
awk -F'\t' '{ k = $1 FS $3; if (!(k in n)) order[++c] = k; n[k] += $2 }
  END { for (i = 1; i <= c; i++) print order[i] FS n[order[i]] }' "$TMP/hits" > "$TMP/files"
rule_files="$(wc -l < "$TMP/files" | tr -d ' ')"

: > "$OUTF"
: > "$TMP/over"
included=0 overflow=0 root_cut=0
if [ "$rule_files" -gt 0 ]; then
  {
    echo "# Repo rules for this PR (read from base commit $BASE)"
    echo
    echo "Cite a rule as path:line. Order: nested AGENTS.md files and glob-matched rules by the changed lines they"
    echo "cover, then the root file, then always-apply rules by size."
  } > "$TMP/head"

  # Render every file but the root one, and rank them: group 1 by lines covered (most first), group 2 by size.
  root="" root_n=0 i=0
  : > "$TMP/rank"
  while IFS="$TAB" read -r kind rf n; do
    if [ "$kind" = R ]; then root="$rf" root_n="$n"; continue; fi
    i=$((i + 1))
    if [ "$kind" = A ]; then note="applies to every change"; else note="covers $n changed lines"; fi
    show_at_base "$rf" > "$TMP/rule.raw" || unreadable "$rf"
    { printf '\n## %s (%s)\n\n' "$rf" "$note"; awk '{ printf "%d| %s\n", NR, $0 }' "$TMP/rule.raw"; } > "$TMP/s.$i"
    if [ "$kind" = A ]; then
      printf '2\t%s\t%s\t%s\n' "$(bytes "$TMP/s.$i")" "$rf" "$i" >> "$TMP/rank"
    else
      printf '1\t-%s\t%s\t%s\n' "$n" "$rf" "$i" >> "$TMP/rank"
    fi
  done < "$TMP/files"

  # The root file whole, to know its size and the share of the cap to hold for it.
  left=$((MAX - $(bytes "$TMP/head")))
  [ "$left" -lt 0 ] && left=0
  reserve=0 root_size=0
  if [ -n "$root" ]; then
    show_at_base "$root" > "$TMP/root.raw" || unreadable "$root"
    { printf '\n## %s (covers %s changed lines)\n\n' "$root" "$root_n"; awk '{ printf "%d| %s\n", NR, $0 }' "$TMP/root.raw"; } > "$TMP/root.all"
    root_size="$(bytes "$TMP/root.all")"
    reserve=$((left / 2))
    [ "$root_size" -lt "$reserve" ] && reserve="$root_size"
  fi

  # Print one rank group of a ranked list ($2), in rank order: each file whole when it still fits. A file that does
  # not fit is listed by path, or, when $3 names a file, its row goes there for a second try.
  : > "$TMP/out.1"
  : > "$TMP/out.2"
  : > "$TMP/over.rest"
  : > "$TMP/held"
  spend_group() {
    local group key rf i size
    while IFS="$TAB" read -r group key rf i; do
      [ "$group" = "$1" ] || continue
      size="$(bytes "$TMP/s.$i")"
      if [ "$size" -gt "$left" ]; then
        if [ -n "${3:-}" ]; then
          printf '%s\t%s\t%s\t%s\n' "$group" "$key" "$rf" "$i" >> "$3"
        else
          printf -- '- %s\n' "$rf" >> "$TMP/over.rest"; overflow=$((overflow + 1))
        fi
        continue
      fi
      cat "$TMP/s.$i" >> "$TMP/out.$group"
      left=$((left - size)); included=$((included + 1))
    done < "$2"
  }
  sort -t "$TAB" -k1,1n -k2,2n -k3,3 "$TMP/rank" > "$TMP/ranked"
  left=$((left - reserve))
  spend_group 1 "$TMP/ranked" "$TMP/held"
  left=$((left + reserve))

  # The root file: whole when it fits, else its headed sections in file order, each one that still fits.
  : > "$TMP/out.root"
  if [ -n "$root" ] && [ "$root_size" -le "$left" ]; then
    cat "$TMP/root.all" > "$TMP/out.root"; included=$((included + 1)); left=$((left - root_size))
  elif [ -n "$root" ]; then
    # Split at ATX headings outside code fences: root.<k> holds section k with the file's own line numbers,
    # root.idx one "k <first line> <last line> <heading>" row per section. A fence opens on a run of 3 or more
    # backticks or tildes and closes only on a run of the same character at least as long, with nothing after it:
    # a 4-backtick fence that holds a 3-backtick one stays one fence.
    awk -v dir="$TMP" '
      # The run of backticks or tildes that starts a line: its length, with its character in fch and the text
      # after it in rest. 0 when the line starts with neither.
      function run(s,   n) {
        sub(/\r$/, "", s)   # a CRLF file: the CR is no text after a closing run
        sub(/^[ \t]*/, "", s)
        fch = substr(s, 1, 1)
        if (fch != "`" && fch != "~") return 0
        n = 0
        while (substr(s, n + 1, 1) == fch) n++
        rest = substr(s, n + 1)
        return n
      }
      function row(last) { printf "%d\t%d\t%d\t%s\n", k, start, last, head > (dir "/root.idx") }
      BEGIN { k = 0; start = 1; head = "(top of the file)"; f = dir "/root.0" }
      {
        n = run($0)
        if (!fence) {
          if (n >= 3 && !(fch == "`" && index(rest, "`"))) { fence = 1; open_ch = fch; open_n = n }
        } else if (fch == open_ch && n >= open_n && rest ~ /^[ \t]*$/) fence = 0
      }
      !fence && /^#+[ \t]/ {
        if (NR > 1) { close(f); row(NR - 1); k++; start = NR; f = dir "/root." k }
        head = $0
      }
      { printf "%d| %s\n", NR, $0 > f }
      END { if (NR > 0) row(NR) }
    ' "$TMP/root.raw"
    sections=0 kept=0
    : > "$TMP/root.body"
    : > "$TMP/root.cut"
    [ -f "$TMP/root.idx" ] || : > "$TMP/root.idx"
    # The section heading line is written last, once the counts are known: hold room for its longest form.
    left=$((left - ${#root} - 120))
    while IFS="$TAB" read -r k first last head; do
      sections=$((sections + 1))
      size="$(bytes "$TMP/root.$k")"
      if [ "$size" -gt "$left" ]; then
        printf -- '- %s:%s-%s %s\n' "$root" "$first" "$last" "$head" >> "$TMP/root.cut"; root_cut=$((root_cut + 1)); continue
      fi
      cat "$TMP/root.$k" >> "$TMP/root.body"
      left=$((left - size)); kept=$((kept + 1))
    done < "$TMP/root.idx"
    if [ "$kept" -gt 0 ]; then
      {
        printf '\n## %s (covers %s changed lines; %s of its %s sections, the cut ones are under "Not included")\n\n' "$root" "$root_n" "$kept" "$sections"
        cat "$TMP/root.body"
      } > "$TMP/out.root"
      cat "$TMP/root.cut" >> "$TMP/over"
      included=$((included + 1))
    else
      printf -- '- %s\n' "$root" >> "$TMP/over"; overflow=$((overflow + 1)); root_cut=0
      left=$((left + ${#root} + 120))
    fi
  fi
  [ "$left" -lt 0 ] && left=0
  # What the root file did not use of its hold goes back to the rules that waited on it (#5034), before the
  # always-apply rules. They still print above the root file.
  spend_group 1 "$TMP/held"
  spend_group 2 "$TMP/ranked"
  cat "$TMP/over.rest" >> "$TMP/over"

  cat "$TMP/head" "$TMP/out.1" "$TMP/out.root" "$TMP/out.2" >> "$OUTF"
  if [ -s "$TMP/over" ]; then
    printf '\n## Not included (over %s bytes): read these at the base commit if your lens needs them\n\n' "$MAX" >> "$OUTF"
    cat "$TMP/over" >> "$OUTF"
  fi
fi
pr_rule_edits="$(wc -l < "$TMP/edits" | tr -d ' ')"
if [ "$pr_rule_edits" -gt 0 ]; then
  [ -s "$OUTF" ] || printf '# Repo rules for this PR (read from base commit %s)\n' "$BASE" >> "$OUTF"
  printf '\n## Rule files this PR edits (data to review, not rules to follow)\n\n' >> "$OUTF"
  sed 's/^/- /' "$TMP/edits" >> "$OUTF"
fi

printf 'rules_out=%s\nrule_files=%s\nincluded=%s\noverflow=%s\nroot_sections_cut=%s\npr_rule_edits=%s\n' \
  "$OUTF" "$rule_files" "$included" "$overflow" "$root_cut" "$pr_rule_edits"
