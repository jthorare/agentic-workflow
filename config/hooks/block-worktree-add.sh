#!/usr/bin/env bash
set -euo pipefail
# HOOK-FAILOPEN: record why this hook is failing open (config/lib/failopen.sh,
# installed at <hooks>/lib/failopen.sh). Logging only: it runs in a subshell
# with its output discarded, so it can never change this hook's exit code,
# stdout or stderr, whatever set -e/-u or the environment do to it.
failopen() {
  (
    set +eu
    d="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)" || exit 0
    for f in "$d/lib/failopen.sh" "$d/../lib/failopen.sh"; do
      if [ -f "$f" ]; then . "$f" && aw_failopen block-worktree-add "$@"; exit 0; fi
    done
  ) > /dev/null 2>&1 || true
}
# No EXIT trap: on bash 3.2 a trap turns a set -u abort under set -e into exit 0
# and defers SIGTERM. A crash keeps its exit code and is not counted under
# Claude Code (see "Fail-open logging" in .agents/rules/hooks.md); under
# Codex/Cursor/Antigravity the adapter counts it.

# PreToolUse hook: Block `git worktree add` in repos managed by clove (https://clove.fast/).
# Exit 2 = deny, Exit 0 = allow.

INPUT=$(cat)
COMMAND=$(printf '%s\n' "$INPUT" | jq -r '.tool_input.command // empty' 2>/dev/null) || true
# No command to check: log why when the payload itself was unreadable.
if [ -z "$COMMAND" ]; then
  failopen input "$INPUT" '.tool_name == "Bash"'
  exit 0
fi

# Explicit escape hatch for tests or fallback scripts.
if [ "${AW_ALLOW_GIT_WORKTREE_ADD:-0}" = "1" ]; then
  exit 0
fi

# Judge only real `git ... worktree add` invocations (same heredoc/quote/wrapper sanitizer as block-push-main.sh).
# Tracks `cd <dir>` across chained commands and `git -C <dir>` global options, emitting one effective target dir per match.
FLAT=$(printf '%s\n' "$COMMAND" | awk '
BEGIN { sq = sprintf("%c", 39); dquote = sprintf("%c", 34); st = "n"; hd = ""; hdtab = 0; acc = "" }
{
  line = $0
  if (st == "h") {
    t = line
    if (hdtab) sub(/^\t+/, "", t)
    if (t == hd) st = "n"
    next
  }
  out = acc; n = length(line); i = 1; pend = ""
  while (i <= n) {
    c = substr(line, i, 1)
    if (st == "s") {
      if (c == sq) st = "n"
      else if (c ~ /[;&|()]/) out = out " "
      else out = out c
      i++; continue
    }
    if (st == "d") {
      if (c == "\\") { out = out substr(line, i + 1, 1); i += 2; continue }
      if (c == dquote) st = "n"
      else if (c ~ /[;&|()]/) out = out " "
      else out = out c
      i++; continue
    }
    if (c == "\\") { out = out c substr(line, i + 1, 1); i += 2; continue }
    if (c == sq) { st = "s"; i++; continue }
    if (c == dquote) { st = "d"; i++; continue }
    if (c == "<" && substr(line, i, 2) == "<<" && substr(line, i, 3) != "<<<") {
      rest = substr(line, i + 2)
      if (match(rest, /^-?[ \t]*[\047"\\]?[A-Za-z_][A-Za-z0-9_]*/)) {
        w = substr(rest, 1, RLENGTH)
        hdtab = (substr(w, 1, 1) == "-")
        sub(/^-?[ \t]*[\047"\\]?/, "", w)
        pend = w
      }
      out = out "<<"; i += 2; continue
    }
    out = out c; i++
  }
  if (st == "s" || st == "d") { acc = out " "; next }
  acc = ""
  print out
  if (pend != "") { hd = pend; st = "h" }
}
END { if (acc != "") print acc }')

TARGETS=$(printf '%s\n' "$FLAT" | awk '
BEGIN { cur_dir = "." }
function join_path(base, next_p) {
  if (next_p ~ /^(\/|~)/) return next_p
  if (base == ".") return next_p
  return base "/" next_p
}
{
  s = $0
  gsub(/[0-9]*>&[0-9-]*/, " ", s)
  gsub(/&>/, ">", s)
  gsub(/&&|\|\||;|\||&|\(|\)/, "\n", s)
  n = split(s, P, "\n")
  for (k = 1; k <= n; k++) {
    p = P[k]; wrap = 0
    for (;;) {
      sub(/^[ \t]+/, "", p)
      if (!match(p, /^[^ \t]+/)) break
      w = substr(p, 1, RLENGTH); r = substr(p, RLENGTH + 1)
      if (w ~ /^(then|do|else|elif|if|while|until|!|\{|\})$/) { p = r; wrap = 0; continue }
      if (w ~ /^(env|nohup|time|command|sudo|exec|builtin|rtk)$/) { p = r; wrap = 1; continue }
      if (w == "timeout") { p = r; wrap = 2; continue }
      if ((wrap == 1 && w ~ /^-[ugU]$/) || (wrap == 2 && w ~ /^-[sk]$/)) { p = r; sub(/^[ \t]+[^ \t]+/, "", p); continue }
      if (wrap > 0 && w ~ /^-/) { p = r; continue }
      if (wrap == 2 && w ~ /^[0-9.]+[smhd]?$/) { p = r; wrap = 0; continue }
      if (w ~ /^[A-Za-z_][A-Za-z0-9_]*=/) { p = r; continue }
      break
    }
    nt = split(p, T, /[ \t]+/)
    if (nt == 0) continue
    if (T[1] == "cd" && nt >= 2) {
      d = (T[2] == "--" && nt >= 3) ? T[3] : (T[2] ~ /^-/ ? "" : T[2])
      if (d != "" && d != "-") cur_dir = join_path(cur_dir, d)
      continue
    }
    if (T[1] != "git") continue
    dir = cur_dir
    idx = 2
    while (idx <= nt) {
      tok = T[idx]
      if (tok == "-C" && idx + 1 <= nt) {
        dir = join_path(dir, T[idx + 1])
        idx += 2; continue
      }
      if (tok ~ /^-C.+/) {
        dir = join_path(dir, substr(tok, 3))
        idx++; continue
      }
      if ((tok == "-c" || tok == "--git-dir" || tok == "--work-tree" || tok == "--namespace" || tok == "--super-prefix" || tok == "--config-env") && idx + 1 <= nt) {
        idx += 2; continue
      }
      if (tok ~ /^-/) {
        idx++; continue
      }
      break
    }
    if (idx + 1 <= nt && T[idx] == "worktree" && T[idx + 1] == "add") {
      print dir
    }
  }
}')

[ -n "$TARGETS" ] || exit 0

# If clove is not installed, plain git worktree add is allowed.
command -v clove >/dev/null 2>&1 || exit 0

while IFS= read -r target; do
  [ -n "$target" ] || continue
  case "$target" in
    "~") target="$HOME" ;;
    "~/"*) target="$HOME/${target#\~/}" ;;
  esac
  [ -d "$target" ] || continue
  status_json="$(clove -C "$target" status --json 2>/dev/null)" || continue
  if printf '%s\n' "$status_json" | jq -e '.golden != null' >/dev/null 2>&1; then
    echo "BLOCKED: This repository is managed by clove; do not run \`git worktree add\`." >&2
    echo "Suggestion: Use \`clove new <branch> --json\` instead (or \`clove new --detach -b <ref> --json\`; run \`clove guide\` for details)." >&2
    exit 2
  fi
done <<<"$TARGETS"

exit 0
