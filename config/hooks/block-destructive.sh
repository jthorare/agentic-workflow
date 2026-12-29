#!/usr/bin/env bash
set -euo pipefail
# Read bytes, not characters (#6259). The jq here (1.7) turns a byte that is not UTF-8 into U+FFFD. With a jq that passes
# raw bytes, a UTF-8 locale makes macOS awk stop and macOS grep match nothing past that byte.
export LC_ALL=C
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

# In the C locale \s is ASCII only. Make every other space a UTF-8 locale counted (no-break space, U+2000 and so on) a plain
# one, but only after the heredoc pass: such a space is part of a shell word, and a plain one there can turn text into a
# heredoc whose end never comes, which hides every line after it.
WIDE_SPACE=$'\xc2\xa0|\xe1\x9a\x80|\xe2\x80[\x80-\x8a\xa8\xa9\xaf]|\xe2\x81\x9f|\xe3\x80\x80'
plain_spaces() { printf '%s\n' "$1" | sed -E "s/$WIDE_SPACE/ /g"; }
SPACED=$(plain_spaces "$COMMAND")

# Judge only the commands themselves (#3621). Text that merely mentions one (a quoted grep pattern, a commit message, a
# heredoc body) must not match. Steps: blank out heredoc bodies and quoted strings, split the rest into simple commands at
# `;`, `&&`, `||` and `|`, and run every rule against one command at a time. A shell `-c` string or `eval` runs its quoted
# text as commands, so a command line holding one is judged unblanked. (block-push-main.sh has its own copy of this
# sanitizer: the hooks ship as single files, with no shared sourced file.)
# A deny prints its reason on stderr: Claude Code shows only stderr on exit 2 (the adapters join stdout and stderr).
if grep -qE '(^|[^[:alnum:]_])(ba|z|da|k)?sh[[:space:]]+(-[a-zA-Z]+[[:space:]]+)*-[a-zA-Z]*c\b|(^|[^[:alnum:]_])eval\b' <<<"$SPACED"; then
  SANITIZED="$SPACED"
else
  # read_command <0|1>: the command with heredoc bodies and quoted text blanked. With 1 it also drops comments, reads a
  # `<<` in `((` as a shift, takes a heredoc word up to the next space or operator, and joins a line that ends in a
  # backslash. The rules judge both readings: this reader is no shell, so the second one only ever adds a deny.
  read_command() {
    printf '%s\n' "$COMMAND" | awk -v bash="$1" '
BEGIN { sq = sprintf("%c", 39); dquote = sprintf("%c", 34); st = "n"; hd = ""; hdtab = 0; cont = 0; inword = 0; pend = "" }
# One pass over an array of the line: substr in a loop and out = out c each cost the length of the line, so their total
# grew with its square.
{
  if (st == "h") {
    t = $0
    if (hdtab) sub(/^\t+/, "", t)
    if (t == hd) st = "n"
    next
  }
  # inword: the line above stopped inside a word. ar counts the parentheses of an open `((`.
  n = split($0, ch, ""); i = 1; joined = cont; cont = 0; esc = 0; ar = 0
  while (i <= n) {
    c = ch[i]
    if (st == "s") { if (c == sq) { st = "n"; printf "%s", c } i++; continue }
    if (st == "d") {
      if (c == "\\") { if (bash && i == n) cont = 1; i += 2; continue }
      if (c == dquote) { st = "n"; printf "%s", c }
      i++; continue
    }
    # A `#` that starts a word starts a comment, unless an escaped space or a continued word is before it.
    if (bash && c == "#" && !ar && (i == 1 ? !(joined && inword) : ch[i - 1] ~ /[ \t;&|()]/ && esc != i - 1)) break
    if (c == "\\") {
      if (bash && i == n) { cont = 1; inword = (i == 1) ? joined && inword : ch[i - 1] !~ /[ \t;&|()]/ || esc == i - 1; break }
      esc = i + 1; printf "%s%s", c, ch[i + 1]; i += 2; continue
    }
    if (ar && c == "(") ar++
    else if (ar && c == ")") { if (--ar < 2) ar = 0 }
    else if (bash && !ar && c == "(" && ch[i + 1] == "(") { ar = 2; printf "(("; i += 2; continue }
    if (c == sq) { st = "s"; printf "%s", c; i++; continue }
    if (c == dquote) { st = "d"; printf "%s", c; i++; continue }
    if (c == "<" && ch[i + 1] == "<") {
      # <<< is a here-string: take all three, or its last two read as a heredoc.
      if (ch[i + 2] == "<") { printf "<<<"; i += 3; continue }
      j = i + 2
      tab = (ch[j] == "-")
      if (tab) j++
      while (ch[j] == " " || ch[j] == "\t") j++
      if (ch[j] == sq || ch[j] == dquote || ch[j] == "\\") j++
      if (!ar && ch[j] ~ /^[A-Za-z_]$/) {
        from = j
        while (j <= n && (bash ? ch[j] !~ /[ \t;&|()<>\047"\\`]/ : ch[j] ~ /^[A-Za-z0-9_]$/)) j++
        pend = substr($0, from, j - from)
        hdtab = tab
      }
      printf "<<"; i += 2; continue
    }
    printf "%s", c; i++
  }
  if (cont) next
  printf "\n"
  if (pend != "") { hd = pend; pend = ""; st = "h" }
}'
  }
  OLD_READING=$(read_command 0)
  BASH_READING=$(read_command 1)
  SANITIZED=$(plain_spaces "$OLD_READING"$'\n'"$BASH_READING" | awk '!seen[$0]++')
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
done <<EOF
$(printf '%s\n' "$SANITIZED" | sed -E $'s/&&|\\|\\||;|\\|/\\\n/g' | grep -aE '\brm\b|\bgit\s+(reset|push|checkout|restore|clean)\b')
EOF

exit 0
