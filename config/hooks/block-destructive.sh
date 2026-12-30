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
      if [ -f "$f" ]; then . "$f" && aw_failopen block-destructive "$@"; exit 0; fi
    done
  ) > /dev/null 2>&1 || true
}
# No EXIT trap: on bash 3.2 a trap turns a set -u abort under set -e into exit 0
# and defers SIGTERM. A crash keeps its exit code and is not counted under
# Claude Code (see "Fail-open logging" in .agents/rules/hooks.md); under
# Codex/Cursor the adapter counts it.

# PreToolUse hook: Block destructive commands
# Reads tool input JSON from stdin. Exit 2 = deny, Exit 0 = allow.

INPUT=$(cat)
COMMAND=$(printf '%s\n' "$INPUT" | jq -r '.tool_input.command // empty' 2>/dev/null) || true
# No command to check: log why when the payload itself was unreadable.
if [ -z "$COMMAND" ]; then
  failopen input "$INPUT" '.tool_name == "Bash"'
  exit 0
fi

# Judge only the commands themselves (#3621). Text that merely mentions one (a quoted grep pattern, a commit message, a
# heredoc body) must not match. Steps: blank out heredoc bodies and quoted strings, split the rest into simple commands at
# `;`, `&&`, `||` and `|`, and run every rule against one command at a time. A shell `-c` string or `eval` runs its quoted
# text as commands, so a command line holding one is judged unblanked. Of a quoted string two facts stay, for the kill-server
# rule: that it ends in the shared tmux server's name, and that it ends in adb. (Without that, the same sanitizer is in
# block-push-main.sh: the hooks ship as single files, with no shared sourced file.)
# A deny prints its reason on stderr: Claude Code shows only stderr on exit 2 (the adapters join stdout and stderr).
if grep -qE '(^|[^[:alnum:]_])(ba|z|da|k)?sh[[:space:]]+(-[a-zA-Z]+[[:space:]]+)*-[a-zA-Z]*c\b|(^|[^[:alnum:]_])eval\b' <<<"$COMMAND"; then
  SANITIZED="$COMMAND"
else
  SANITIZED=$(printf '%s\n' "$COMMAND" | awk '
function kept(q) {
  if (q ~ /(^|\/)(sindri-launch|default)$/) return "/sindri-launch"
  if (q ~ /(^|[^A-Za-z0-9])[Aa][Dd][Bb][}]?$/) return "adb"
  return ""
}
BEGIN { sq = sprintf("%c", 39); dquote = sprintf("%c", 34); st = "n"; hd = ""; hdtab = 0 }
{
  line = $0
  if (st == "h") {
    t = line
    if (hdtab) sub(/^\t+/, "", t)
    if (t == hd) st = "n"
    next
  }
  out = ""; n = length(line); i = 1; pend = ""
  while (i <= n) {
    c = substr(line, i, 1)
    if (st == "s") { if (c == sq) { st = "n"; out = out kept(q) c } else q = q c; i++; continue }
    if (st == "d") {
      if (c == "\\") { i += 2; continue }
      if (c == dquote) { st = "n"; out = out kept(q) c } else q = q c
      i++; continue
    }
    if (c == "\\") { out = out c substr(line, i + 1, 1); i += 2; continue }
    if (c == sq) { st = "s"; q = ""; out = out c; i++; continue }
    if (c == dquote) { st = "d"; q = ""; out = out c; i++; continue }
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
  print out
  if (pend != "") { hd = pend; st = "h" }
}')
fi

while IFS= read -r SEG; do
  [ -n "$SEG" ] || continue

  # rm with recursive and force flags in any combination
  # Catches: rm -rf, rm -r -f, rm -r --force, rm --recursive -f, rm -rfd, etc.
  if grep -qE '\brm\b' <<<"$SEG" && \
     grep -qE '(\s-[a-zA-Z]*r|\s--recursive)' <<<"$SEG" && \
     grep -qE '(\s-[a-zA-Z]*f|\s--force)' <<<"$SEG"; then
    echo "BLOCKED: rm -rf is destructive and irreversible." >&2
    echo "Suggestion: Use 'trash' or 'mv' to a backup location instead." >&2
    exit 2
  fi

  # git reset --hard
  if grep -qE '\bgit\s+reset\s+--hard\b' <<<"$SEG"; then
    echo "BLOCKED: git reset --hard discards all uncommitted changes." >&2
    echo "Suggestion: Use 'git stash' to save changes, or 'git reset --soft' to unstage." >&2
    exit 2
  fi

  # git push --force (but NOT --force-with-lease)
  # Match --force followed by whitespace or end-of-string to avoid matching --force-with-lease
  if grep -qE '\bgit\s+push\s+.*--force(\s|$)' <<<"$SEG" && \
     ! grep -qE '\bgit\s+push\s+.*--force-with-lease\b' <<<"$SEG"; then
    echo "BLOCKED: git push --force can overwrite remote history." >&2
    echo "Suggestion: Use 'git push --force-with-lease' for safer force pushes, or create a PR." >&2
    exit 2
  fi

  # git checkout . (anchored to end of command to avoid false positive on .gitignore etc.)
  if grep -qE '\bgit\s+checkout\s+(--\s+)?\.\s*$' <<<"$SEG"; then
    echo "BLOCKED: git checkout . discards all unstaged changes." >&2
    echo "Suggestion: Use 'git stash' to save changes, or checkout specific files." >&2
    exit 2
  fi

  # git restore . (modern equivalent of git checkout -- .)
  if grep -qE '\bgit\s+restore\s+(--\s+)?\.\s*$' <<<"$SEG"; then
    echo "BLOCKED: git restore . discards all unstaged changes." >&2
    echo "Suggestion: Use 'git stash' to save changes, or restore specific files." >&2
    exit 2
  fi

  # git clean -f (any flag combo containing f, or --force long form)
  if grep -qE '\bgit\s+clean\b' <<<"$SEG" && \
     grep -qE '(\s-[a-zA-Z]*f|\s--force)' <<<"$SEG"; then
    echo "BLOCKED: git clean -f permanently deletes untracked files." >&2
    echo "Suggestion: Use 'git clean -n' (dry run) first to preview what would be deleted." >&2
    exit 2
  fi

  # tmux kill-server without a private socket path (#7062): by name (-L), a TMUX_TMPDIR whose folder is missing makes tmux use /tmp
  # without a word, and there the same name is the server that holds every agent's terminal. That server's own path is refused too.
  # adb has a kill-server of its own. A segment that starts with kill-server follows a tmux `\;`.
  if grep -qE "(^[[:space:]]*|(^|[[:space:]({\`\"'/])tmux[[:space:]]+(.*[[:space:]])?|^[[:space:]]*(\"|\\$)[^[:space:]]*[[:space:]]+(.*[[:space:]])?)kill-serv(er?)?([^[:alnum:]_-]|\$)" <<<"$SEG" && \
     ! grep -qE "^[[:space:]]*[\"\$][^[:space:]]*[Aa][Dd][Bb][}\"]*[[:space:]]" <<<"$SEG" && \
     { ! grep -qE "[[:space:]]-S[[:space:]]*[\"'/\$~].*kill-serv" <<<"$SEG" || \
       grep -qE "[[:space:]]-S.*[/\"'](sindri-launch|default)[\"']*[[:space:]].*kill-serv" <<<"$SEG"; }; then
    echo "BLOCKED: tmux kill-server without a private socket path can end the server that holds every agent's terminal." >&2
    echo "Suggestion: name your own server by its full socket path in every call: tmux -S <your scratch folder>/t.sock kill-server" >&2
    exit 2
  fi
done <<EOF
$(printf '%s\n' "$SANITIZED" | awk '{ gsub(/&&|\|\||;|\|/, "\n"); print }')
EOF

exit 0
