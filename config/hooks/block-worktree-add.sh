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
  echo "BLOCKED: block-worktree-add could not check the command: $1 failed." >&2
  echo "Suggestion: ask the person to run \`$probe\` in their own terminal, because your shell is blocked. It must answer ok; if it doesn't, fix PATH or the tool, then try again." >&2
  exit 2
}

# PreToolUse hook: keep worktrees in the one place each repo allows (D13). Exit 2 = deny, Exit 0 = allow.
# - A Sindri-profiled repo (its root, or a folder inside it, is a top-level `repos[].path` of the live Sindri profile):
#   deny `git worktree add`, a direct `clove new`, and (Claude Code only) the EnterWorktree tool and Agent calls with
#   `isolation: "worktree"`. The reason points to `sindri worktree create <branch> --json` (MCP `worktree_create`).
#   An add that names a start point (a baseline commit, a PR head) is denied like any other: `sindri worktree create
#   <branch> --base <ref> --json` makes that tree (#5154).
# - A clove repo that is not profiled (https://clove.fast/): deny `git worktree add`; `clove new` stays allowed.
# - Any other repo: allow.
# The profile is read in process (AW_SINDRI_PROFILE, else ${AW_SINDRI_HOME:-$AW_STATE_DIR/sindri-app}/profile/profile.yaml,
# the same order as SettingsFromEnvironment.cs). The hook never runs `sindri` and never starts serve.
# AW_SINDRI_DISABLE=1 skips the Sindri check (only the clove rule applies). AW_ALLOW_RAW_WORKTREE=1 (or the older
# AW_ALLOW_GIT_WORKTREE_ADD=1) in the hook's own environment allows everything; a `VAR=1` prefix inside the command is
# not the hook's environment and changes nothing.
# Codex, Cursor and Antigravity have no EnterWorktree tool and no Agent isolation: they reach this hook through their
# shell-command adapters only (config/hooks/adapters/), so only the Bash path applies to them.

INPUT=$(cat) || unreadable cat
META=$(printf '%s\n' "$INPUT" | jq -r '[.tool_name // "", .cwd // "", .tool_input.isolation // "", .tool_input.path // ""] | map(tostring) | join("\u001f")' 2>/dev/null) || META=""
# Fields split on the unit separator (0x1f): a tab is IFS whitespace, and read would merge two empty fields.
IFS=$'\037' read -r TOOL PAYLOAD_CWD ISOLATION ENTER_PATH <<<"$META" || true

# Escape hatch for tests or fallback scripts: the hook's environment only.
if [ "${AW_ALLOW_RAW_WORKTREE:-0}" = "1" ] || [ "${AW_ALLOW_GIT_WORKTREE_ADD:-0}" = "1" ]; then
  exit 0
fi

# Relative targets resolve against the payload's cwd when it names a folder, else the hook's own cwd.
BASE_DIR="$PWD"
if [ -n "$PAYLOAD_CWD" ] && [ -d "$PAYLOAD_CWD" ]; then BASE_DIR="$PAYLOAD_CWD"; fi

SINDRI_ROOTS=""
SINDRI_ROOTS_READ=0
sindri_profile() {
  printf '%s' "${AW_SINDRI_PROFILE:-${AW_SINDRI_HOME:-${AW_STATE_DIR:-$HOME/.agentic-workflow}/sindri-app}/profile/profile.yaml}"
}

# The command was read, the profile was not. The path is printed with ~ for HOME.
unreadable_profile() {
  local path
  # Without HOME and an AW_* path there is no path to name. The guard keeps set -e from ending the hook with exit 1.
  if ! path="$(sindri_profile 2>/dev/null)"; then
    echo "BLOCKED: block-worktree-add could not check the command: HOME is not set, so the Sindri profile has no path." >&2
    echo "Suggestion: ask the person to set HOME where the agent runs, then try again." >&2
    exit 2
  fi
  if [ -n "${HOME:-}" ]; then case "$path" in "$HOME"/*) path="~${path#"$HOME"}" ;; esac; fi
  echo "BLOCKED: block-worktree-add could not check the command: awk failed to read the Sindri profile $path." >&2
  echo "Suggestion: ask the person to run \`echo ok | awk 1\` in their own terminal, because your shell is blocked. It must answer ok; if it does, check that the file is readable." >&2
  exit 2
}

# Prints the profiled repo roots, one per line, each as written and (when it exists) with symlinks resolved.
sindri_roots() {
  local profile root real raw
  profile="$(sindri_profile 2>/dev/null)" || return 1
  [ -f "$profile" ] || return 0
  # Top-level `repos:` only (sandbox.repos, launch.repos and projects[].repos are other keys): block list items, as
  # `sindri repo add` writes them, or flow-mapping items (`- { name: x, path: /p }`).
  raw=$(LC_ALL=C awk '
    function emit(v) {
      sub(/[ \t]+#.*$/, "", v); sub(/^[ \t]+/, "", v); sub(/[ \t]+$/, "", v)
      if (v ~ /^".*"$/ || v ~ /^\047.*\047$/) v = substr(v, 2, length(v) - 2)
      if (v != "") print v
    }
    /^repos:[ \t]*(#.*)?$/ { inr = 1; next }
    inr && /^[^ \t#-]/ { inr = 0 }
    !inr { next }
    {
      line = $0
      # Only dashes at the column of the repo list start an item; deeper ones are lists nested inside an item.
      if (match(line, /^ *-/)) {
        dashcol = RLENGTH
        if (listcol == "") listcol = dashcol
        if (dashcol != listcol) next
      }
      if (match(line, /^ *-[ \t]*\{/)) {
        if (match(line, /[{,][ \t]*path:[ \t]*[^,}]+/)) { v = substr(line, RSTART, RLENGTH); sub(/^[{,][ \t]*path:/, "", v); emit(v) }
        next
      }
      # An item: the key after "- " sets the column its sibling keys use; a deeper `path:` belongs to a nested map.
      if (match(line, /^ *-[ \t]+/)) {
        keycol = RLENGTH
        rest = substr(line, RLENGTH + 1)
        if (rest ~ /^path:/) { v = rest; sub(/^path:/, "", v); emit(v) }
        next
      }
      if (keycol != "" && match(line, /^ *path:/) && RLENGTH - 5 == keycol) { v = substr(line, RLENGTH + 1); emit(v) }
    }' "$profile" 2>/dev/null) || return 1
  while IFS= read -r root; do
    [ -n "$root" ] || continue
    case "$root" in "~") root="$HOME" ;; "~/"*) root="$HOME/${root#\~/}" ;; esac
    root="${root%/}"; [ -n "$root" ] || root="/"
    printf '%s\n' "$root"
    if real="$(cd -- "$root" 2>/dev/null && pwd -P)" && [ "$real" != "$root" ]; then printf '%s\n' "$real"; fi
  done <<<"$raw"
}

# Exit 0 when the folder (absolute, symlinks resolved) is a profiled repo root or inside one.
profiled() {
  local dir="$1" root
  [ "${AW_SINDRI_DISABLE:-0}" = "1" ] && return 1
  if [ "$SINDRI_ROOTS_READ" = 0 ]; then SINDRI_ROOTS="$(sindri_roots)" || unreadable_profile; SINDRI_ROOTS_READ=1; fi
  [ -n "$SINDRI_ROOTS" ] || return 1
  while IFS= read -r root; do
    [ -n "$root" ] || continue
    case "$dir" in "$root"|"$root"/*) return 0 ;; esac
    [ "$root" = "/" ] && return 0
  done <<<"$SINDRI_ROOTS"
  return 1
}

# Prints the absolute, symlink-resolved folder for a target as the command wrote it; fails when it doesn't exist.
resolve_dir() {
  local t="$1"
  case "$t" in
    "~") t="$HOME" ;;
    "~/"*) t="$HOME/${t#\~/}" ;;
    /*) ;;
    *) t="$BASE_DIR/$t" ;;
  esac
  [ -d "$t" ] || return 1
  (cd -- "$t" 2>/dev/null && pwd -P)
}

sindri_deny() {
  echo "BLOCKED: $1 in a Sindri-profiled repo ($2)." >&2
  echo "Suggestion: Use \`sindri worktree create <branch> --json\` (or the MCP tool \`worktree_create\`) instead; it makes a tracked worktree in the repo's one worktree root. To start from a commit, a branch or a PR head, add \`--base <ref>\` (MCP \`base\`)." >&2
  echo "For the commit you are on, pass its sha: \`--base \"\$(git rev-parse HEAD)\"\`. Sindri refuses \`--base HEAD\`, because it reads the base in the repo's main checkout. If \`sindri\` does not know \`--base\`, it is an older install: run the toolkit's \`setup.sh\` again." >&2
  exit 2
}

# Claude Code's own worktree tools. Entering an existing worktree (EnterWorktree with `path`) makes none, so it stays allowed.
case "$TOOL" in
  EnterWorktree|Agent)
    if [ "$TOOL" = Agent ] && [ "$ISOLATION" != worktree ]; then exit 0; fi
    if [ "$TOOL" = EnterWorktree ] && [ -n "$ENTER_PATH" ]; then exit 0; fi
    here="$(resolve_dir "$BASE_DIR")" || exit 0
    if profiled "$here"; then
      if [ "$TOOL" = EnterWorktree ]; then sindri_deny "do not use the EnterWorktree tool" "$here"; fi
      sindri_deny "do not start an Agent with isolation: \"worktree\"" "$here"
    fi
    exit 0
    ;;
esac

COMMAND=$(printf '%s\n' "$INPUT" | jq -r '.tool_input.command // empty' 2>/dev/null) || true
# No command to check: log why when the payload itself was unreadable.
if [ -z "$COMMAND" ]; then
  failopen input "$INPUT" '.tool_name == "Bash"'
  exit 0
fi

# Judge only real `git ... worktree add` and `clove ... new` invocations (same heredoc/quote/wrapper sanitizer as
# block-push-main.sh). Tracks `cd <dir>` across chained commands and `git -C <dir>` / `clove -C <dir>` global options,
# emitting "<git|clove><TAB><effective target dir>" per match.
# Every awk here runs in the C locale: it reads the command byte by byte, and the macOS awk stops on half a UTF-8
# character. All the characters it looks for are ASCII, and every other byte passes through unchanged.
# read_command <0|1>: the command with heredoc bodies dropped and quotes taken off. With 1 it also drops comments, reads
# a `<<` in `((` as a shift, takes a heredoc word up to the next space or operator, and joins a line that ends in a
# backslash. Both readings are judged: this reader is no shell, so the second one only ever adds a deny.
read_command() {
  printf '%s\n' "$COMMAND" | LC_ALL=C awk -v bash="$1" '
BEGIN { sq = sprintf("%c", 39); dquote = sprintf("%c", 34); st = "n"; hd = ""; hdtab = 0; open = 0; cont = 0; inword = 0; pend = ""; opened = 0 }
# One pass over an array of the line, printed as it is read: substr in a loop and out = out c each cost the length of
# the line, so their total grew with its square.
{
  if (st == "h") {
    t = $0
    if (hdtab) sub(/^\t+/, "", t)
    if (t == hd) st = "n"
    next
  }
  # A line that a backslash continues goes on: inword says that it stopped inside a word. ar counts the parentheses of an
  # open `((`, where `<<` is a shift and not a heredoc. opened: a double-quoted string holds `$(`, so this reader can be
  # wrong about which quotes are open; no # is a comment until a line ends outside them.
  n = split($0, ch, ""); i = 1; joined = cont; cont = 0; esc = 0; ar = 0
  while (i <= n) {
    c = ch[i]
    if (st == "s") {
      if (c == sq) st = "n"
      else if (c ~ /[;&|()]/) printf " "
      else printf "%s", c
      i++; continue
    }
    if (st == "d") {
      if (c == "\\") { if (bash && i == n) cont = 1; else printf "%s", ch[i + 1]; i += 2; continue }
      if (c == "$" && ch[i + 1] == "(") opened = 1
      if (c == dquote) st = "n"
      else if (c ~ /[;&|()]/) printf " "
      else printf "%s", c
      i++; continue
    }
    # A `#` that starts a word starts a comment: the rest of the line is dropped, so a quote or a `<<` in it means
    # nothing. A `#` behind an escaped space, or behind a word that a backslash continues from the line above, is text.
    if (bash && c == "#" && !ar && !opened && (i == 1 ? !(joined && inword) : ch[i - 1] ~ /[ \t;&|()]/ && esc != i - 1)) break
    if (c == "\\") {
      # At the end of a line, the backslash and the newline go away, as bash reads them.
      if (bash && i == n) { cont = 1; inword = (i == 1) ? joined && inword : ch[i - 1] !~ /[ \t;&|()]/ || esc == i - 1; break }
      esc = i + 1; printf "%s%s", c, ch[i + 1]; i += 2; continue
    }
    if (ar && c == "(") ar++
    else if (ar && c == ")") { if (--ar < 2) ar = 0 }
    else if (bash && !ar && c == "(" && ch[i + 1] == "(") { ar = 2; printf "(("; i += 2; continue }
    if (c == sq) { st = "s"; i++; continue }
    if (c == dquote) { st = "d"; i++; continue }
    if (c == "<" && ch[i + 1] == "<") {
      # <<< is a here-string: take all three, or its last two read as a heredoc.
      if (ch[i + 2] == "<") { printf "<<<"; i += 3; continue }
      j = i + 2
      tab = (ch[j] == "-")
      if (tab) j++
      while (ch[j] == " " || ch[j] == "\t") j++
      if (ch[j] == sq || ch[j] == dquote || ch[j] == "\\") j++
      if (!ar && ch[j] ~ /^[A-Za-z_]$/) {
        # The end word runs to the next space, quote or operator: `END-X` is one word.
        pend = ""
        while (j <= n && (bash ? ch[j] !~ /[ \t;&|()<>\047"\\`]/ : ch[j] ~ /^[A-Za-z0-9_]$/)) pend = pend ch[j++]
        hdtab = tab
      }
      printf "<<"; i += 2; continue
    }
    printf "%s", c; i++
  }
  if (cont) { open = 1; next }
  # Inside quotes the logical line goes on: the newline is a space.
  if (st == "s" || st == "d") { printf " "; open = 1; pend = ""; next }
  printf "\n"; open = 0; opened = 0
  if (pend != "") { hd = pend; pend = ""; st = "h" }
}
END { if (open) printf "\n" }'
}

# targets <a reading>: one line per worktree add or clove new in it.
targets() {
  printf '%s\n' "$1" | LC_ALL=C awk '
BEGIN { cur_dir = "." }
# Each folder is printed once: the loop below starts a process per line, however many adds the command holds.
function target(kind, d,   key) { key = kind "\t" d; if (key in printed) return; printed[key] = 1; print key }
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
    if (T[1] == "clove") {
      dir = cur_dir
      idx = 2
      while (idx <= nt) {
        tok = T[idx]
        if (tok == "-C" && idx + 1 <= nt) { dir = join_path(dir, T[idx + 1]); idx += 2; continue }
        if (tok ~ /^-C.+/) { dir = join_path(dir, substr(tok, 3)); idx++; continue }
        if (tok ~ /^-/) { idx++; continue }
        break
      }
      if (idx <= nt && T[idx] == "new") target("clove", dir)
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
      target("git", dir)
    }
  }
}'
}

# Each reading has its own `cd` chain, so each is judged apart; a line found by both is judged once.
PLAIN=$(read_command 0) || unreadable awk
FLAT=$(read_command 1) || unreadable awk
PLAIN_TARGETS=$(targets "$PLAIN") || unreadable awk
FLAT_TARGETS=$(targets "$FLAT") || unreadable awk
TARGETS=$(printf '%s\n%s\n' "$PLAIN_TARGETS" "$FLAT_TARGETS" | awk '$0 != "" && !seen[$0]++') || unreadable awk

[ -n "$TARGETS" ] || exit 0

HAVE_CLOVE=0
command -v clove >/dev/null 2>&1 && HAVE_CLOVE=1

# In a profiled repo every raw add is denied, with or without a start point, -b, -B or --detach: `sindri worktree
# create --base <ref>` covers a baseline commit and a PR head too (#5154).
while IFS=$'\t' read -r kind target; do
  [ -n "$target" ] || continue
  dir="$(resolve_dir "$target")" || continue
  if profiled "$dir"; then
    if [ "$kind" = clove ]; then sindri_deny "do not run \`clove new\` directly" "$dir"; fi
    sindri_deny "do not run \`git worktree add\`" "$dir"
  fi
  # A non-profiled clove repo: `clove new` is the right tool; only raw `git worktree add` is denied.
  [ "$kind" = git ] || continue
  [ "$HAVE_CLOVE" = 1 ] || continue
  # $dir comes from `pwd -P`, so it is absolute and can't be read as an option (-C takes its value as the next word).
  status_json="$(clove -C "$dir" status --json 2>/dev/null)" || continue
  if printf '%s\n' "$status_json" | jq -e '.golden != null' >/dev/null 2>&1; then
    echo "BLOCKED: This repository is managed by clove; do not run \`git worktree add\`." >&2
    echo "Suggestion: Use \`clove new <branch> --json\` instead (or \`clove new --detach -b <ref> --json\`; run \`clove guide\` for details)." >&2
    exit 2
  fi
done <<<"$TARGETS"

exit 0
