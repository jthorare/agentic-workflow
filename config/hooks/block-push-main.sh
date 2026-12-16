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
      if [ -f "$f" ]; then . "$f" && aw_failopen block-push-main "$@"; exit 0; fi
    done
  ) > /dev/null 2>&1 || true
}
# No EXIT trap: on bash 3.2 a trap turns a set -u abort under set -e into exit 0
# and defers SIGTERM. A crash keeps its exit code and is not counted under
# Claude Code (see "Fail-open logging" in .agents/rules/hooks.md); under
# Codex/Cursor the adapter counts it.

# PreToolUse hook: Block git push to main/master
# Exit 2 = deny, Exit 0 = allow.

INPUT=$(cat)
COMMAND=$(printf '%s\n' "$INPUT" | jq -r '.tool_input.command // empty' 2>/dev/null) || true
# No command to check: log why when the payload itself was unreadable.
if [ -z "$COMMAND" ]; then
  failopen input "$INPUT" '.tool_name == "Bash"'
  exit 0
fi

# Judge only the push command itself (#3621, #3679). Text that merely mentions a push (a heredoc body, a quoted commit
# message, an echo) must not match, and a real push must not slip through because of how it is written. Steps:
#   1. Drop heredoc bodies. Take the quote characters off quoted text but keep the text, and turn `;`, `&`, `|`, `(`, `)`
#      and newlines inside quotes into spaces, so quoted text can't split a command and a quoted target ("main") stays.
#   2. Split at `;`, `&&`, `||`, `|`, `&`, `(` and `)` into simple commands.
#   3. Per command, skip what can come before `git`: `then do else elif if while until ! { }`, VAR=x words, and the wrappers
#      env, nohup, time, command, sudo, exec, builtin (with their `-options`) and timeout (with its options and duration).
#   4. Keep the commands that now start with `git push`, with git's own options between the two words skipped
#      (`-C <dir>`, `-c <k=v>`, `--git-dir <dir>`, `--no-pager`, ...), so `git -C <dir> push origin main` is judged too.
# Each kept push carries the directory it runs in (#4873), because a bare push lands on that repo's branch, and the hook's
# own directory is the session's checkout, not a worktree the command names:
#   `-C <dir>` of the push itself; else the last `cd <dir>` (or `pushd <dir>`) before it in the same command (a cd inside
#   `( ... )` ends at the `)`); else the payload's `.cwd`; else the hook's own directory.
# A relative directory is read against the next one in that order. `~` and `$HOME` are expanded, no other variable is:
# a directory the hook can't read gives no branch, and the bare push is allowed (it fails open, like a non-git directory).
# A deny prints its reason on stderr: Claude Code shows only stderr on exit 2 (the adapters join stdout and stderr).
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
# One line per push: `git push <rest>`, a tab, then the directory the command names (empty when it names none).
PUSHES=$(printf '%s\n' "$FLAT" | awk '
function join(base, d) { if (base == "" || d ~ /^[\/~$]/) return d; return base "/" d }
BEGIN { cdir = ""; depth = 0 }
{
  s = $0
  gsub(/[0-9]*>&[0-9-]*/, " ", s)
  gsub(/&>/, ">", s)
  gsub(/\(/, "\n(\n", s)
  gsub(/\)/, "\n)\n", s)
  gsub(/&&|\|\||;|\||&/, "\n", s)
  n = split(s, P, "\n")
  for (k = 1; k <= n; k++) {
    p = P[k]; wrap = 0
    if (p == "(") { depth++; stack[depth] = cdir; continue }
    if (p == ")") { if (depth > 0) { cdir = stack[depth]; depth-- } continue }
    for (;;) {
      sub(/^[ \t]+/, "", p)
      if (!match(p, /^[^ \t]+/)) break
      w = substr(p, 1, RLENGTH); r = substr(p, RLENGTH + 1)
      if (w ~ /^(then|do|else|elif|if|while|until|!|\{|\})$/) { p = r; wrap = 0; continue }
      if (w ~ /^(env|nohup|time|command|sudo|exec|builtin)$/) { p = r; wrap = 1; continue }
      if (w == "timeout") { p = r; wrap = 2; continue }
      if ((wrap == 1 && w ~ /^-[ugU]$/) || (wrap == 2 && w ~ /^-[sk]$/)) { p = r; sub(/^[ \t]+[^ \t]+/, "", p); continue }
      if (wrap > 0 && w ~ /^-/) { p = r; continue }
      if (wrap == 2 && w ~ /^[0-9.]+[smhd]?$/) { p = r; wrap = 0; continue }
      if (w ~ /^[A-Za-z_][A-Za-z0-9_]*=/) { p = r; continue }
      break
    }
    q = p
    gsub(/[ \t]+[0-9]*>+[ \t]*[^ \t]+/, "", q)
    if (q ~ /^(cd|pushd)[ \t]+[^ \t]+[ \t]*$/) {
      sub(/^(cd|pushd)[ \t]+/, "", q); sub(/[ \t]+$/, "", q)
      # A target the hook cannot expand (a variable other than $HOME, $(...), a backtick) is unknown: forget it, so the
      # push is judged like a bare one, by the payload cwd or the hook dir (review of #4873: `cd "$X" && git push`).
      unknown = (q ~ /[$`]/ && q !~ /^\$(HOME|\{HOME\})(\/[^$`]*)?$/)
      cdir = (q == "-" || unknown) ? "" : join(cdir, q)
      continue
    }
    if (p !~ /^git[ \t]/) continue
    r = substr(p, 4); dir = cdir
    for (;;) {
      sub(/^[ \t]+/, "", r)
      if (!match(r, /^[^ \t]+/)) break
      w = substr(r, 1, RLENGTH)
      if (w !~ /^-/) break
      r = substr(r, RLENGTH + 1)
      if (w == "-C" || w == "-c" || w ~ /^--(git-dir|work-tree|namespace|config-env|super-prefix)$/) {
        sub(/^[ \t]+/, "", r); a = ""
        if (match(r, /^[^ \t]+/)) { a = substr(r, 1, RLENGTH); r = substr(r, RLENGTH + 1) }
        if (w == "-C") dir = join(dir, a)
      }
    }
    if (r ~ /^push([ \t]|$)/) { gsub(/\t/, " ", r); print "git " r "\t" dir }
  }
}')
[ -n "$PUSHES" ] || exit 0

CMDS=$(cut -f1 <<<"$PUSHES")

# Check if pushing to main or master explicitly (with optional flags before remote, and refspec support)
# Blocks: git push origin main, git push -u origin main, git push --set-upstream origin main, git push origin HEAD:main
# Allows: git push origin main:feature (pushing main TO a non-main refspec)
MAIN_PUSHES="$(grep -E '\bgit\s+push\b.*\b(main|master)\b' <<<"$CMDS" || true)"
if [ -n "$MAIN_PUSHES" ] && grep -qvE '\bgit\s+push\b.*\b(main|master)\s*:' <<<"$MAIN_PUSHES"; then
  echo "BLOCKED: Pushing directly to main/master is not allowed." >&2
  echo "Suggestion: Create a feature branch and open a pull request instead." >&2
  exit 2
fi

# Check if pushing with current branch being main/master (bare push without explicit non-main destination)
# Handles: git push, git push origin, git push --tags, git push -u origin (each as its own command, so
# `git push && echo done` counts)
# The branch is the one of the directory the push runs in (see the order above), never just the hook's own.
BASE=$(printf '%s\n' "$INPUT" | jq -r '.cwd // empty' 2>/dev/null) || true
if [ -z "$BASE" ] || [ ! -d "$BASE" ]; then BASE="$PWD"; fi
while IFS=$'\t' read -r cmd dir; do
  if grep -qE '\bgit\s+push(\s+(-[a-zA-Z]|--[a-zA-Z-]+=?\S*)\s*)*\s*($|2>)' <<<"$cmd" || \
     grep -qE '\bgit\s+push\s+(-\S+\s+(\S+\s+)?)*origin\s*($|2>)' <<<"$cmd"; then
    # shellcheck disable=SC2088,SC2016  # the patterns match the literal text `~/` and `$HOME/` of the command
    case "$dir" in
      "") dir="$BASE" ;;
      "~") dir="${HOME:-}" ;;
      "~/"*) dir="${HOME:-}/${dir#\~/}" ;;
      '$HOME'/*) dir="${HOME:-}/${dir#\$HOME/}" ;;
      '${HOME}'/*) dir="${HOME:-}/${dir#\$\{HOME\}/}" ;;
      /*) ;;
      *) dir="$BASE/$dir" ;;
    esac
    # Note: returns "" in a non-git or unreadable directory: the branch check silently passes (known limitation)
    CURRENT_BRANCH=$(git -C "$dir" branch --show-current 2>/dev/null || echo "")
    if [ "$CURRENT_BRANCH" = "main" ] || [ "$CURRENT_BRANCH" = "master" ]; then
      echo "BLOCKED: You are on '$CURRENT_BRANCH'. Pushing directly to main/master is not allowed." >&2
      echo "Suggestion: Create a feature branch and open a pull request instead." >&2
      exit 2
    fi
  fi
done <<<"$PUSHES"

exit 0
