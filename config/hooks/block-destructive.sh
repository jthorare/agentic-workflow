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

# A tool this hook needs that fails (stopped, killed or missing) blocks the command: only exit 2 blocks, and any other
# code would let it run unchecked.
# The probe answers ok when the tool works. Not --version: macOS sed and cat exit 1 on it. The agent's own shell is
# blocked, so the person runs it.
# unreadable <tool>
unreadable() {
  local probe="echo ok | $1"
  case "$1" in
    awk) probe='echo ok | awk 1' ;;
    sed) probe='echo ok | sed -n p' ;;
    grep) probe='echo ok | grep ok' ;;
    jq) probe='echo ok | jq -rR .' ;;
  esac
  echo "BLOCKED: block-destructive could not check the command: $1 failed." >&2
  echo "Suggestion: ask the person to run \`$probe\` in their own terminal, because your shell is blocked. It must answer ok; if it doesn't, fix PATH or the tool, then try again." >&2
  exit 2
}

# PreToolUse hook: Block destructive commands
# Reads tool input JSON from stdin. Exit 2 = deny, Exit 0 = allow.

INPUT=$(cat) || unreadable cat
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
SPACED=$(plain_spaces "$COMMAND") || unreadable sed

# pick <grep options> <pattern>: the lines of stdin that match, none when none does. Fails when grep itself fails.
pick() {
  local rc=0
  grep -a "$@" || rc=$?
  [ "$rc" -le 1 ]
}

# Judge only the commands themselves (#3621). Text that merely mentions one (a quoted grep pattern, a commit message, a
# heredoc body) must not match. Steps: blank out heredoc bodies and quoted strings, split the rest into simple commands at
# `;`, `&&`, `||` and `|`, and run every rule against one command at a time. A shell `-c` string or `eval` runs its quoted
# text as commands, so a command line holding one is judged unblanked. (block-push-main.sh has its own copy of this
# sanitizer: the hooks ship as single files, with no shared sourced file.)
# A deny prints its reason on stderr: Claude Code shows only stderr on exit 2 (the adapters join stdout and stderr).
# read_command <0|1>: the command with heredoc bodies and quoted text blanked. With 1 a comment is dropped as the shell
# drops it, so a quote or a `<<` inside one opens nothing.
read_command() {
  printf '%s\n' "$COMMAND" | awk -v comments="$1" '
BEGIN { sq = sprintf("%c", 39); dquote = sprintf("%c", 34); st = "n"; hd = ""; hdtab = 0 }
# One pass over an array of the line: substr in a loop and out = out c each cost the length of the line, so their total
# grew with its square.
{
  if (st == "h") {
    t = $0
    if (hdtab) sub(/^\t+/, "", t)
    if (t == hd) st = "n"
    next
  }
  n = split($0, ch, ""); i = 1; from = 0; len = 0
  # A line after a backslash continues the word before it.
  if (!continued) word = 0
  continued = 0
  while (i <= n) {
    c = ch[i]
    if (st == "s") { if (c == sq) { st = "n"; printf "%s", c } i++; word = 1; continue }
    if (st == "d") {
      word = 1
      if (c == "\\") { i += 2; continue }
      if (c == dquote) { st = "n"; printf "%s", c }
      i++; continue
    }
    # A comment starts at a # that starts a word, and ends with the line.
    if (comments && c == "#" && !word) break
    if (c == "\\") {
      if (i == n) continued = 1
      else word = 1
      printf "%s%s", c, ch[i + 1]; i += 2; continue
    }
    word = (index(" \t;&|()<>", c) == 0)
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
      if (ch[j] ~ /^[A-Za-z_]$/) {
        from = j
        while (ch[j] ~ /^[A-Za-z0-9_]$/) j++
        len = j - from
        hdtab = tab
      }
      printf "<<"; i += 2; continue
    }
    printf "%s", c; i++
  }
  printf "\n"
  if (len > 0) { hd = substr($0, from, len); st = "h" }
}'
}

SHELL_STRING='(^|[^[:alnum:]_])(ba|z|da|k)?sh[[:space:]]+(-[a-zA-Z]+[[:space:]]+)*-[a-zA-Z]*c\b|(^|[^[:alnum:]_])eval\b'
FOUND=$(printf '%s\n' "$SPACED" | pick -E "$SHELL_STRING") || unreadable grep
if [ -n "$FOUND" ]; then
  SANITIZED="$SPACED"
else
  SANITIZED=$(read_command 1) || unreadable awk
  # Inside `"$(...)"`, `${...}`, backticks, `((` and `$'...'` this reader can take a # for a comment that the shell does
  # not. There the command is also judged with its comments kept, so dropping one never lets a command through.
  case "$COMMAND" in
    *'$('* | *'${'* | *"\$'"* | *'`'* | *'(('*)
      KEPT=$(read_command 0) || unreadable awk
      SANITIZED+=$'\n'"$KEPT" ;;
  esac
  SANITIZED=$(plain_spaces "$SANITIZED") || unreadable sed
fi

# One pass per pattern over all the simple commands at once: a grep per command and pattern took over 60 s on a few
# thousand of them. Each rule keeps the lines that match every one of its patterns.
SPLIT=$(printf '%s\n' "$SANITIZED" | sed -E $'s/&&|\\|\\||;|\\|/\\\n/g') || unreadable sed
SEGMENTS=$(printf '%s\n' "$SPLIT" |
  pick -E '\brm\b|\bgit\s+(reset|push|checkout|restore|clean)\b') || unreadable grep
[ -n "$SEGMENTS" ] || exit 0
segments() { printf '%s\n' "$SEGMENTS"; }

# deny <matching lines> <reason> <suggestion>: blocks when there is a matching line.
deny() {
  [ -n "$1" ] || return 0
  echo "BLOCKED: $2" >&2
  echo "Suggestion: $3" >&2
  exit 2
}

# rm with recursive and force flags in any combination
# Catches: rm -rf, rm -r -f, rm -r --force, rm --recursive -f, rm -rfd, etc.
HITS=$(segments | pick -E '\brm\b' | pick -E '(\s-[a-zA-Z]*r|\s--recursive)' |
  pick -E '(\s-[a-zA-Z]*f|\s--force)') || unreadable grep
deny "$HITS" "rm -rf is destructive and irreversible." "Use 'trash' or 'mv' to a backup location instead."

# git reset --hard
HITS=$(segments | pick -E '\bgit\s+reset\s+--hard\b') || unreadable grep
deny "$HITS" "git reset --hard discards all uncommitted changes." \
  "Use 'git stash' to save changes, or 'git reset --soft' to unstage."

# git push --force (but NOT --force-with-lease)
# Match --force followed by whitespace or end-of-string to avoid matching --force-with-lease
HITS=$(segments | pick -E '\bgit\s+push\s+.*--force(\s|$)' |
  pick -vE '\bgit\s+push\s+.*--force-with-lease\b') || unreadable grep
deny "$HITS" "git push --force can overwrite remote history." \
  "Use 'git push --force-with-lease' for safer force pushes, or create a PR."

# git checkout . (anchored to end of command to avoid false positive on .gitignore etc.)
HITS=$(segments | pick -E '\bgit\s+checkout\s+(--\s+)?\.\s*$') || unreadable grep
deny "$HITS" "git checkout . discards all unstaged changes." \
  "Use 'git stash' to save changes, or checkout specific files."

# git restore . (modern equivalent of git checkout -- .)
HITS=$(segments | pick -E '\bgit\s+restore\s+(--\s+)?\.\s*$') || unreadable grep
deny "$HITS" "git restore . discards all unstaged changes." \
  "Use 'git stash' to save changes, or restore specific files."

# git clean -f (any flag combo containing f, or --force long form)
HITS=$(segments | pick -E '\bgit\s+clean\b' | pick -E '(\s-[a-zA-Z]*f|\s--force)') || unreadable grep
deny "$HITS" "git clean -f permanently deletes untracked files." \
  "Use 'git clean -n' (dry run) first to preview what would be deleted."

exit 0
