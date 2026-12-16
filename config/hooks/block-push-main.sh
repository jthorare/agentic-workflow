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
# A relative directory is read against the next one in that order. `git --git-dir <dir>` (or `--git-dir=<dir>`) wins
# over all of them: the branch is the one that git dir has checked out (#5016).
# How a `cd` is read (#5016): its flags (`-L`, `-P`, `-e`, `-@`, `--`) are skipped, a bare `cd` goes to $HOME, `cd -`
# forgets the directory. `pushd <dir>` remembers the directory before it and `popd` goes back to that one. A `popd`
# with no `pushd` before it, `popd -n` and `popd +N` keep the current directory. A bare `pushd`, `pushd +N` and `pushd -N` forget the directory.
# `~`, `$HOME` and `${HOME}` are expanded, alone or with a path behind them. No other variable is:
#   - `cd $VAR`, `cd $(...)`, `pushd $VAR` or `--git-dir $VAR`: the target is unknown, so the hook forgets it and judges
#     the push by the next source in the order above (the payload cwd, then the hook dir). A session on main stays
#     blocked, a session in a feature worktree stays allowed.
#   - `git -C $VAR push`: the literal text is not a directory, so there is no branch and the bare push is allowed. The
#     hook fails open here, as it does for any directory that does not exist or is not a git repo.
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
# One line per push, three fields with the byte 0x1c between them (a tab would fold two empty fields into one):
# `git push <rest>`, the directory the command names, the git dir it names (each empty when it names none).
PUSHES=$(printf '%s\n' "$FLAT" | awk '
function join(base, d) { if (base == "" || d ~ /^[\/~$]/) return d; return base "/" d }
# A path the hook cannot expand: a variable other than $HOME, $(...), a backtick.
function unknown(d) { return (d ~ /[$`]/ && d !~ /^\$(HOME|\{HOME\})(\/[^$`]*)?$/) }
BEGIN { cdir = ""; depth = 0; nd = 0; SEP = "\034" }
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
    if (p == "(") { depth++; stack[depth] = cdir; ndstack[depth] = nd; continue }
    if (p == ")") { if (depth > 0) { cdir = stack[depth]; nd = ndstack[depth]; depth-- } continue }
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
    if (q ~ /^(cd|pushd|popd)([ \t]|$)/) {
      sub(/[ \t]+$/, "", q)
      nw = split(q, A, /[ \t]+/); verb = A[1]; i = 2
      # popd: back to the directory before the matching pushd. With no pushd before it the shell stays where it is
      # (popd fails), and `popd -n` / `popd +N` drop a stack entry without moving: keep the dir. After -n or +N the
      # hook no longer knows the stack, so a later popd keeps the dir too.
      if (verb == "popd") {
        if (nw >= 2 && A[2] != "+0") { nd = 0; continue }
        if (nd > 0) { cdir = dstack[nd]; nd-- }
        continue
      }
      if (verb == "cd") while (i <= nw && A[i] ~ /^-[LPe@]+$/) i++
      if (i <= nw && A[i] == "--") i++
      if (nw - i >= 1) continue
      t = (i <= nw) ? A[i] : ""
      if (verb == "pushd") {
        # A bare pushd swaps the top two of the stack, +N and -N rotate it: the hook does not know where that lands.
        if (t == "" || t ~ /^[+-]/) { cdir = ""; continue }
        nd++; dstack[nd] = cdir
      }
      # A target the hook cannot expand is unknown: forget it, so the push is judged like a bare one, by the payload
      # cwd or the hook dir (review of #4873: `cd "$X" && git push`). A bare `cd` goes to $HOME.
      if (t == "") cdir = "~"
      else if (t == "-" || unknown(t)) cdir = ""
      else cdir = join(cdir, t)
      continue
    }
    if (p !~ /^git[ \t]/) continue
    r = substr(p, 4); dir = cdir; gd = ""
    for (;;) {
      sub(/^[ \t]+/, "", r)
      if (!match(r, /^[^ \t]+/)) break
      w = substr(r, 1, RLENGTH)
      if (w !~ /^-/) break
      r = substr(r, RLENGTH + 1)
      if (w == "-C" || w == "-c" || w ~ /^--(git-dir|work-tree|namespace|config-env|super-prefix|attr-source)$/) {
        sub(/^[ \t]+/, "", r); a = ""
        if (match(r, /^[^ \t]+/)) { a = substr(r, 1, RLENGTH); r = substr(r, RLENGTH + 1) }
        if (w == "-C") dir = join(dir, a)
        if (w == "--git-dir") gd = unknown(a) ? "" : a
      } else if (w ~ /^--git-dir=/) {
        a = substr(w, 11); gd = unknown(a) ? "" : a
      }
    }
    if (r ~ /^push([ \t]|$)/) { gsub(/\t/, " ", r); print "git " r SEP dir SEP gd }
  }
}')
[ -n "$PUSHES" ] || exit 0

CMDS=$(cut -d $'\034' -f1 <<<"$PUSHES")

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
# resolve_dir <dir> <base>: sets RESOLVED. Empty is <base>; `~`, `$HOME` and `${HOME}` are expanded, alone or with a path;
# a relative directory is read against <base>.
resolve_dir() {
  # shellcheck disable=SC2088,SC2016  # the patterns match the literal text `~/` and `$HOME/` of the command
  case "$1" in
    "") RESOLVED="$2" ;;
    "~" | '$HOME' | '${HOME}') RESOLVED="${HOME:-}" ;;
    "~/"*) RESOLVED="${HOME:-}/${1#\~/}" ;;
    '$HOME'/*) RESOLVED="${HOME:-}/${1#\$HOME/}" ;;
    '${HOME}'/*) RESOLVED="${HOME:-}/${1#\$\{HOME\}/}" ;;
    /*) RESOLVED="$1" ;;
    *) RESOLVED="$2/$1" ;;
  esac
}
while IFS=$'\034' read -r cmd dir gitdir; do
  if grep -qE '\bgit\s+push(\s+(-[a-zA-Z]|--[a-zA-Z-]+=?\S*)\s*)*\s*($|2>)' <<<"$cmd" || \
     grep -qE '\bgit\s+push\s+(-\S+\s+(\S+\s+)?)*origin\s*($|2>)' <<<"$cmd"; then
    resolve_dir "$dir" "$BASE"; dir="$RESOLVED"
    # Note: returns "" in a non-git or unreadable directory: the branch check silently passes (known limitation)
    if [ -n "$gitdir" ]; then
      # git reads a relative --git-dir against the directory the command runs in.
      resolve_dir "$gitdir" "$dir"
      CURRENT_BRANCH=$(git --git-dir "$RESOLVED" branch --show-current 2>/dev/null || echo "")
    else
      CURRENT_BRANCH=$(git -C "$dir" branch --show-current 2>/dev/null || echo "")
    fi
    if [ "$CURRENT_BRANCH" = "main" ] || [ "$CURRENT_BRANCH" = "master" ]; then
      echo "BLOCKED: You are on '$CURRENT_BRANCH'. Pushing directly to main/master is not allowed." >&2
      echo "Suggestion: Create a feature branch and open a pull request instead." >&2
      exit 2
    fi
  fi
done <<<"$PUSHES"

exit 0
