#!/usr/bin/env bash
# aw:external-write-guard — PreToolUse hook matching gh pr
# merge|comment|review, Linear save_*/create_*/delete_*, and Slack send_*
# tools. Pushing a feature branch and opening a PR are deliberately NOT
# matched (pushes to the base branch stay blocked by block-push-main.sh).
# Denies "needs the user" only when the current turn began with an
# auto-continue (Task 4's turn-state); allows otherwise. Two exemptions: a
# meta-harness lane, and the gh commands a repo's own base branch allows for
# that repo (.agentic-workflow/hooks.json). Deterministic
# pre-rules only — a model never decides this (repo-wide rule).
# Per RF-5: any tool call reaching this hook that isn't actually one of the
# matched external-write tools always allows — a matcher misconfiguration
# must never turn into a silent default-deny.
set -uo pipefail
# HOOK-FAILOPEN: record why this hook is failing open (config/lib/failopen.sh,
# installed at <hooks>/lib/failopen.sh). Logging only: it runs in a subshell
# with its output discarded, so it can never change this hook's exit code,
# stdout or stderr, whatever set -e/-u or the environment do to it.
failopen() {
  (
    set +eu
    d="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)" || exit 0
    for f in "$d/lib/failopen.sh" "$d/../lib/failopen.sh"; do
      if [ -f "$f" ]; then . "$f" && aw_failopen external-write-guard "$@"; exit 0; fi
    done
  ) > /dev/null 2>&1 || true
}
# No EXIT trap: on bash 3.2 a trap turns a set -u abort under set -e into exit 0. A crash keeps its exit code and
# is not counted under Claude Code (see "Fail-open logging" in .agents/rules/hooks-protocol.md); under Codex/Cursor the
# adapter counts it. The one trap is on TERM: Claude Code's host timeout sends TERM to the whole process group, so a
# slow foreground command dies at once and the hook logs `host-term`, then re-raises TERM (exit 143, as without it).
# A TERM sent to this pid alone would wait for the foreground command; the host doesn't send that.
trap 'failopen host-term; trap - TERM; kill -TERM $$' TERM

if [ -n "${AW_JUDGE_CHILD:-}" ]; then
  echo '{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"allow"}}'
  exit 0
fi

allow() {
  echo '{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"allow"}}'
  exit 0
}
deny() {
  jq -nc --arg r "$1" '{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"deny","permissionDecisionReason":$r}}'
  exit 0
}

INPUT="$(cat 2>/dev/null || true)"
[ -n "$INPUT" ] || { failopen empty-input; allow; }
command -v jq > /dev/null 2>&1 || { failopen jq-missing; allow; }

TOOL_NAME="$(printf '%s' "$INPUT" | jq -r '.tool_name // empty')"
COMMAND="$(printf '%s' "$INPUT" | jq -r '.tool_input.command // empty')"

is_matched_external_write() {
  case "$TOOL_NAME" in
    Bash)
      case "$COMMAND" in
        *"gh pr merge"*|*"gh pr comment"*|*"gh pr review"*) return 0 ;;
        *) return 1 ;;
      esac
      ;;
    mcp__claude_ai_Linear__save_*|mcp__claude_ai_Linear__create_*|mcp__claude_ai_Linear__delete_*) return 0 ;;
    mcp__claude_ai_Slack__slack_send_*) return 0 ;;
    # Codex/Cursor register the same servers under their own names (the
    # Cursor adapter normalizes to mcp__<server>__<tool>): match any server
    # literally named linear/Linear or slack/Slack.
    mcp__[Ll]inear__save_*|mcp__[Ll]inear__create_*|mcp__[Ll]inear__delete_*) return 0 ;;
    mcp__[Ss]lack__slack_send_*) return 0 ;;
    *) return 1 ;;
  esac
}

# RF-5: only the exact matched set ever denies — everything else allows,
# even if this hook was mistakenly wired to a broader matcher.
# An unreadable payload has no tool name, so it can never match: log why.
is_matched_external_write || { [ -n "$TOOL_NAME" ] || failopen input "$INPUT"; allow; }

# q93 JG-01/02: a meta-harness lane or the meta itself (AW_META_TEAM and AW_META_LANE, exported by scripts/meta-lane.sh) works
# unattended by design and never has a human turn to reset auto_continued_at, so it is never denied. Interactive sessions keep the block.
[ -n "${AW_META_TEAM:-}" ] && [ -n "${AW_META_LANE:-}" ] && allow

# --- A repo's own exception: externalWriteGuard in .agentic-workflow/hooks.json (docs/hooks/external-write-guard.md) ---
# Runs only for a gh command that is about to be refused, so an ordinary call pays nothing. Everything it can't read is a refusal.

# parse_gh_calls: the Bash command on stdin. Prints one line per gated gh command, `<merge|comment|review> <owner/name>`, and
# `refuse <cause>` for each one it can't tell or never allows (the causes are in repo_allows_unattended). A gh command must be plain:
# `gh` is its first word, it names its repo, its words hold no variable, substitution or glob, there is no heredoc in the call, and
# every flag is a known one. Gated text in any other command (a loop, timeout, bash -c, eval, xargs, echo) refuses too.
parse_gh_calls() {
  LC_ALL=C awk '
function slug(s) {
  sub(/^https?:\/\//, "", s); sub(/^github\.com\//, "", s)
  # Keep both the jq argument and the refusal bounded, even for a payload-sized -R or PR link.
  if (length(s) > 256 || s !~ /^[A-Za-z0-9._-]+\/[A-Za-z0-9._-]+$/) return ""
  return tolower(s)
}
function refuse(cause) { print "refuse " cause }
function fail(cause) { if (bad == "") bad = cause }
function target(t) { if (t == "" || (tgt != "" && tgt != t)) fail("repo"); else tgt = t }
# One flag that takes a value; only -R and --repo matter.
function value(name, v) { if (name == "R" || name == "repo") target(slug(v)) }
function judge(verb,   i, j, w, name, eq, pos, only, shortval, shortbool, longval, longbool, c, u) {
  bad = dyn ? "dynamic" : ""; tgt = ""; pos = 0; only = 0
  shortval = "bFR"; longval = " body body-file repo "
  if (verb == "merge") { shortval = shortval "At"; shortbool = "dmrs"; longval = longval "author-email match-head-commit subject "; longbool = " delete-branch merge rebase squash " }
  if (verb == "comment") { shortbool = "ew"; longval = longval "attach "; longbool = " create-if-none delete-last edit-last editor web yes " }
  if (verb == "review") { shortbool = "acr"; longbool = " approve comment request-changes " }
  for (i = 4; i <= nw && bad == ""; i++) {
    w = W[i]
    if (!only && w == "--") { only = 1; continue }
    if (!only && w ~ /^--/) {
      eq = index(w, "="); name = eq ? substr(w, 3, eq - 3) : substr(w, 3)
      if (index(longval, " " name " ")) { if (eq) value(name, substr(w, eq + 1)); else if (i < nw) value(name, W[++i]); else fail("flag") }
      # These go around the merge rules of the repo, or merge at a time nobody chose: never unattended.
      else if (name ~ /^(admin|auto|disable-auto)$/) fail("never")
      else if (!index(longbool, " " name " ")) fail("flag")
      continue
    }
    if (!only && w ~ /^-./) {
      for (j = 2; j <= length(w); j++) {
        c = substr(w, j, 1)
        if (index(shortval, c)) {
          if (j < length(w)) { u = substr(w, j + 1); sub(/^=/, "", u); value(c, u) }
          else if (i < nw) value(c, W[++i]); else fail("flag")
          break
        }
        if (!index(shortbool, c)) { fail("flag"); break }
      }
      continue
    }
    # The pull request: a number, a branch, or a link that names its own repo.
    if (++pos > 1) { fail("flag"); continue }
    if (index(w, "://")) {
      u = w
      if (!match(u, /^https?:\/\/github\.com\/[A-Za-z0-9._-]+\/[A-Za-z0-9._-]+\/pull\/[0-9]+/)) { fail("repo"); continue }
      u = substr(u, 1, RLENGTH); sub(/\/pull\/[0-9]+$/, "", u); target(slug(u))
    }
  }
  # With no repo named, gh picks one from the folder it runs in, and the hook does not know that folder.
  if (tgt == "") fail("norepo")
  if (bad != "") refuse(bad); else print verb " " tgt
}
# A redirect goes with its target, so the target must be a plain file name or number: bash expands the word after >& twice, even
# in single quotes, and in `>&-gh` it ends the target at the dash.
function endword() {
  if (inword && redir && cur !~ /^(-|[A-Za-z0-9_.,\/~+:@%=][A-Za-z0-9_.,\/~+:@%=-]*)$/) refuse("redirect")
  if (inword && !redir) W[++nw] = cur
  if (inword) redir = 0
  cur = ""; inword = 0
}
function endcmd(   i, text) {
  endword()
  if (redir) { refuse("redirect"); redir = 0 }
  if (nw > 0) {
    text = W[1]
    for (i = 2; i <= nw; i++) text = text " " W[i]
    # A separator can put the body on a line of its own. Refuse the compound call before clearing its header.
    if (W[1] ~ /^(for|select|while|until|do|if|then|elif|else|case)$/) refuse("wrapped")
    else if (W[1] == "gh" && W[2] == "pr" && W[3] ~ /^(merge|comment|review)$/) judge(W[3])
    else if (text ~ GATED || (W[1] == "gh" && (W[2] ~ /^-/ || (W[2] == "pr" && W[3] ~ /^-/)))) refuse("wrapped")
    else if (W[1] == "gh" && (W[2] ~ /\$/ || (W[2] == "pr" && W[3] ~ /\$/))) refuse("dynamic")
  }
  nw = 0; dyn = 0
  split("", W)
}
function add(c) { cur = cur c; inword = 1 }
BEGIN {
  SQ = "\047"; DQ = "\042"; st = "n"; nw = 0
  # The gated commands in a text, with any flags (and their values) between the words.
  flags = "(-[^ \t\n]*[ \t\n]+([^- \t\n][^ \t\n]*[ \t\n]+)?)*"
  GATED = "gh[ \t\n]+" flags "pr[ \t\n]+" flags "(merge|comment|review)"
}
{
  line = $0; n = length(line); joined = 0
  for (i = 1; i <= n; i++) {
    c = substr(line, i, 1); nx = substr(line, i + 1, 1)
    # Appending one byte at a time copies a long repo name on every iteration.
    if (c ~ /[A-Za-z0-9._-]/) {
      start = i
      while (i < n && substr(line, i + 1, 1) ~ /[A-Za-z0-9._-]/) i++
      add(substr(line, start, i - start + 1)); continue
    }
    if (st == "s") { if (c == SQ) st = "n"; else add(c); continue }
    if (st == "d") {
      if (c == DQ) st = "n"
      else if (c == "\\") { if (i == n) joined = 1; else if (nx ~ /[$`"\\]/) { add(nx); i++ } else add(c) }
      # These hold quotes of their own, so where this word ends is more than this reads.
      else if (c == "`" || (c == "$" && nx ~ /[({[]/)) { refuse("dynamic"); exit }
      else { if (c == "$") dyn = 1; add(c) }
      continue
    }
    if (c == "\\") { if (i == n) joined = 1; else { add(nx); i++ } }
    else if (c == SQ) { st = "s"; inword = 1 }
    else if (c == DQ) { st = "d"; inword = 1 }
    else if (c == " " || c == "\t") endword()
    # Only a line that is all comment is skipped. After a command a # may be text (in arithmetic, a pattern, an expansion), and
    # then the rest of the line, dropped, could hide a second command.
    else if (c == "#" && !inword) {
      if (nw == 0 && !redir && substr(line, 1, i - 1) ~ /^[ \t]*$/) break
      refuse("comment"); exit
    }
    # The end of these words is more than this reads: a $-quoted word, a backtick, ${ and $[, arithmetic, and a ( that belongs to a word.
    else if (c == "`" || (c == "$" && (nx == SQ || nx ~ /[{[]/))) { refuse("dynamic"); exit }
    else if (c == "(" && (nx == "(" || (inword && cur !~ /\$$/))) { refuse("dynamic"); exit }
    else if (c == "&" && nx == ">") endword()
    else if (c == ">" || c == "<") {
      # So is a heredoc or a process substitution. Any other redirect goes, with its target word.
      if ((c == "<" && nx == "<") || nx == "(") { refuse("heredoc"); exit }
      if (cur ~ /^[0-9]+$/) { cur = ""; inword = 0 }
      endword(); redir = 1
      if (nx ~ /[>&|]/) i++
    }
    else if (c ~ /[;&|()]/) endcmd()
    else { if (c ~ /[$*?{]/ || c == "[") dyn = 1; add(c) }
  }
  if (joined) next
  if (st == "n") endcmd(); else add("\n")
}
END { if (st != "n") refuse("quote"); else endcmd() }'
}

# remote_slug <url>: owner/name in lower case for a github.com remote, else nothing.
remote_slug() {
  local u="$1"
  case "$u" in
    https://github.com/*) u="${u#https://github.com/}" ;;
    ssh://git@github.com/*) u="${u#ssh://git@github.com/}" ;;
    git@github.com:*) u="${u#git@github.com:}" ;;
    *) return 0 ;;
  esac
  u="${u%/}"; u="${u%.git}"
  printf '%s' "$u" | tr '[:upper:]' '[:lower:]'
}

# base_ref <remote>: that remote's default branch as this checkout last fetched it; 1 when it never was.
base_ref() {
  local ref
  ref="$(git -C "$SESSION_CWD" symbolic-ref -q "refs/remotes/$1/HEAD" 2> /dev/null)" || ref=""
  for ref in ${ref:+"$ref"} "refs/remotes/$1/main" "refs/remotes/$1/master"; do
    git -C "$SESSION_CWD" show-ref --verify -q "$ref" 2> /dev/null && { printf '%s' "$ref"; return 0; }
  done
  return 1
}

# ref_allows <ref> <owner/name> <calls>: hooks.json on that ref allows every one of the calls for that repo. Read from the ref, never
# from the working copy: an unmerged edit must not open the hook.
ref_allows() {
  local config verb repo
  config="$(GIT_NO_LAZY_FETCH=1 git -C "$SESSION_CWD" show "$1:.agentic-workflow/hooks.json" 2> /dev/null)" || return 1
  while read -r verb repo; do
    # `repo` keeps the exception at home: a fork's main carries the same file.
    [ "$repo" = "$2" ] && printf '%s' "$config" | jq -es --arg c "gh pr $verb" --arg t "$repo" '
      length == 1 and (.[0] | .version == 1 and (.externalWriteGuard | (.repo | ascii_downcase) == $t
        and (.allowUnattended | type == "array" and any(.[]; . == $c))))' > /dev/null 2>&1 || return 1
  done <<< "$3"
  return 0
}

# 0 only when every gated gh command of the call names one repo, a remote of this checkout points at it, and its base branch allows
# them. Otherwise 1, with the cause and what to change in WHY: an unattended session reads nothing else.
repo_allows_unattended() {
  local calls cause target r ref found=1 fetch=""
  calls="$(printf '%s\n' "$COMMAND" | parse_gh_calls)" || calls=""
  cause="$(printf '%s\n' "$calls" | awk '$1 == "refuse" { print $2; exit }')"
  target="$(printf '%s\n' "$calls" | awk '{ print $2 }' | sort -u)"
  if [ -z "$cause" ]; then
    case "$target" in *$'\n'*) cause=repo ;; */*) ;; *) cause=wrapped ;; esac
  fi
  case "$cause" in
    "") ;;
    norepo) WHY="it names no repo" ;;
    never) WHY="--admin, --auto and --disable-auto are never open" ;;
    dynamic) WHY="the call holds a variable, \$(...), a backtick, a glob or arithmetic; write the values out, and put long text in a file for --body-file" ;;
    redirect) WHY="the call holds a redirect to something other than a plain file name" ;;
    comment) WHY="the call holds a # after a command; leave the comment out" ;;
    heredoc) WHY="the call holds a heredoc; write the file in an earlier call, then pass --body-file" ;;
    repo) WHY="a call may name one repo only, as owner/name or a github.com link" ;;
    flag) WHY="it has a flag the hook doesn't know, a flag without its value, or a second pull request" ;;
    quote) WHY="a quote is not closed" ;;
    *) WHY="gh is not the first word of its command: it is in a loop, an if, timeout, bash -c or quoted text" ;;
  esac
  [ -z "$cause" ] || return 1
  # gh reads -R owner/name on the host GH_HOST names. Set in the command, the hook can't follow it.
  case "$COMMAND" in *GH_HOST*) WHY="it sets GH_HOST"; return 1 ;; esac
  case "${GH_HOST:-github.com}" in github.com) ;; *) WHY="GH_HOST names another host"; return 1 ;; esac
  SESSION_CWD="$(printf '%s' "$INPUT" | jq -r '.cwd // empty' 2> /dev/null)"
  # Never the hook's own folder: it may be another checkout.
  case "$SESSION_CWD" in /*) ;; *) WHY="the tool didn't say which folder the session is in"; return 1 ;; esac
  # Several remotes may point at the repo. One that was never fetched says nothing; every other one must allow the calls.
  WHY="no remote of this checkout points at $target; if that is the new address of this repo, run: git remote add ${target%%/*} https://github.com/$target.git, then git fetch ${target%%/*}"
  while IFS= read -r r; do
    [ -n "$r" ] || continue
    [ "$(remote_slug "$(git -C "$SESSION_CWD" remote get-url "$r" 2> /dev/null)")" = "$target" ] || continue
    ref="$(base_ref "$r")" || { fetch="$r"; continue; }
    if ! ref_allows "$ref" "$target" "$calls"; then
      WHY="hooks.json on ${ref#refs/remotes/}, as last fetched, doesn't allow it for $target; if it was added since, run: git fetch $r"
      return 1
    fi
    found=0
  done <<< "$(git -C "$SESSION_CWD" remote 2> /dev/null)"
  [ -z "$fetch" ] || WHY="the remote $fetch was never fetched; run: git fetch $fetch"
  return "$found"
}

SESSION_ID="$(printf '%s' "$INPUT" | jq -r '.session_id // empty')"
SESSIONS_DIR="${AW_JUDGE_SESSIONS_DIR:-${AW_STATE_DIR:-$HOME/.agentic-workflow}/judge/sessions}"
SESSION_FILE="$SESSIONS_DIR/$SESSION_ID.json"

if [ -z "$SESSION_ID" ]; then
  failopen session-id-missing
elif [ -f "$SESSION_FILE" ]; then
  AUTO_CONTINUED_AT="$(jq -r '.auto_continued_at // empty' "$SESSION_FILE" 2>/dev/null)"
  JQ_RC=$?
  [ "$JQ_RC" -ne 0 ] && [ -z "$AUTO_CONTINUED_AT" ] && failopen session-state-unreadable
  if [ -n "$AUTO_CONTINUED_AT" ]; then
    REASON="This turn auto-continued without the user — external writes (merge/PR comments/reviews/Linear/Slack) need the user's own turn first."
    if [ "$TOOL_NAME" = Bash ]; then
      repo_allows_unattended && allow
      REASON="$REASON The repo's exception (.agentic-workflow/hooks.json) doesn't cover this command: $WHY. The right form: gh pr merge 123 --squash -R owner/name."
    fi
    deny "$REASON"
  fi
fi

allow
