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
# is not counted under Claude Code (see "Fail-open logging" in .agents/rules/hooks.md); under Codex/Cursor the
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

# --- A repo's own exception: externalWriteGuard in .agentic-workflow/hooks.json (.agents/rules/hooks.md) ---
# Runs only for a gh command that is about to be refused, so an ordinary call pays nothing. Everything it can't read is a refusal.

# parse_gh_calls: the Bash command on stdin. Prints one line per gated gh command, `<merge|comment|review> <owner/name>` or
# `<...> -` when it names no repo, and `refuse` for anything it can't tell. A gh command must be plain: `gh` is its first word, its
# words hold no variable, substitution or glob, there is no heredoc, and every flag is a known one. Gated text in any other
# command (bash -c, eval, xargs, echo) refuses too.
parse_gh_calls() {
  LC_ALL=C awk '
function slug(s,   P) {
  sub(/^https?:\/\//, "", s); sub(/^github\.com\//, "", s)
  if (s !~ /^[A-Za-z0-9._-]+\/[A-Za-z0-9._-]+$/) return ""
  return tolower(s)
}
function refuse() { print "refuse" }
function target(t) { if (t == "" || (tgt != "" && tgt != t)) bad = 1; else tgt = t }
# One flag that takes a value; only -R and --repo matter.
function value(name, v) { if (name == "R" || name == "repo") target(slug(v)) }
function judge(verb,   i, j, w, name, eq, pos, only, shortval, shortbool, longval, longbool, c, u) {
  bad = dyn; tgt = ""; pos = 0; only = 0
  shortval = "bFR"; longval = " body body-file repo "
  if (verb == "merge") { shortval = shortval "At"; shortbool = "dmrs"; longval = longval "author-email match-head-commit subject "; longbool = " admin auto delete-branch disable-auto merge rebase squash " }
  if (verb == "comment") { shortbool = "ew"; longbool = " create-if-none delete-last edit-last editor web yes " }
  if (verb == "review") { shortbool = "acr"; longbool = " approve comment request-changes " }
  for (i = 4; i <= nw && !bad; i++) {
    w = W[i]
    if (!only && w == "--") { only = 1; continue }
    if (!only && w ~ /^--/) {
      eq = index(w, "="); name = eq ? substr(w, 3, eq - 3) : substr(w, 3)
      if (index(longval, " " name " ")) { if (eq) value(name, substr(w, eq + 1)); else if (i < nw) value(name, W[++i]); else bad = 1 }
      else if (!index(longbool, " " name " ")) bad = 1
      continue
    }
    if (!only && w ~ /^-./) {
      for (j = 2; j <= length(w); j++) {
        c = substr(w, j, 1)
        if (index(shortval, c)) {
          if (j < length(w)) { u = substr(w, j + 1); sub(/^=/, "", u); value(c, u) }
          else if (i < nw) value(c, W[++i]); else bad = 1
          break
        }
        if (!index(shortbool, c)) { bad = 1; break }
      }
      continue
    }
    # The pull request: a number, a branch, or a link that names its own repo.
    if (++pos > 1) { bad = 1; continue }
    if (index(w, "://")) {
      u = w
      if (!match(u, /^https?:\/\/github\.com\/[A-Za-z0-9._-]+\/[A-Za-z0-9._-]+\/pull\/[0-9]+/)) { bad = 1; continue }
      u = substr(u, 1, RLENGTH); sub(/\/pull\/[0-9]+$/, "", u); target(slug(u))
    }
  }
  # With no repo named, gh picks one from the folder: only the first command of the call surely runs in the session folder.
  if (bad || (tgt == "" && ncmd > 1)) refuse(); else print verb " " (tgt == "" ? "-" : tgt)
}
function endword() { if (inword && !redir) W[++nw] = cur; if (inword) redir = 0; cur = ""; inword = 0 }
function endcmd(   i, text) {
  endword(); redir = 0
  if (nw > 0) {
    ncmd++; text = W[1]
    for (i = 2; i <= nw; i++) text = text " " W[i]
    if (W[1] == "gh" && W[2] == "pr" && W[3] ~ /^(merge|comment|review)$/) judge(W[3])
    else if (text ~ /gh pr (merge|comment|review)/ || (W[1] == "gh" && (W[2] ~ /^-/ || (W[2] == "pr" && W[3] ~ /^-/)))) refuse()
  }
  nw = 0; dyn = 0
  split("", W)
}
function add(c) { cur = cur c; inword = 1 }
BEGIN { SQ = "\047"; DQ = "\042"; st = "n"; nw = 0; ncmd = 0 }
{
  line = $0; n = length(line); joined = 0
  for (i = 1; i <= n; i++) {
    c = substr(line, i, 1); nx = substr(line, i + 1, 1)
    if (st == "s") { if (c == SQ) st = "n"; else add(c); continue }
    if (st == "d") {
      if (c == DQ) st = "n"
      else if (c == "\\") { if (i == n) joined = 1; else if (nx ~ /[$`"\\]/) { add(nx); i++ } else add(c) }
      else { if (c == "$" || c == "`") dyn = 1; add(c) }
      continue
    }
    if (c == "\\") { if (i == n) joined = 1; else { add(nx); i++ } }
    else if (c == SQ) { st = "s"; inword = 1 }
    else if (c == DQ) { st = "d"; inword = 1 }
    else if (c == " " || c == "\t") endword()
    else if (c == "#" && !inword) break
    else if (c == "&" && nx == ">") endword()
    else if (c == ">" || c == "<") {
      # A heredoc or a process substitution is more than this reads. Any other redirect goes, with its target word.
      if ((c == "<" && nx == "<") || nx == "(") { refuse(); exit }
      if (cur ~ /^[0-9]+$/) { cur = ""; inword = 0 }
      endword(); redir = 1
      while (substr(line, i + 1, 1) ~ /[>&|]/) i++
    }
    else if (c ~ /[;&|()]/) endcmd()
    else { if (c ~ /[$`*?{]/ || c == "[") dyn = 1; add(c) }
  }
  if (joined) next
  if (st == "n") endcmd(); else add("\n")
}
END { if (st != "n") refuse(); else endcmd() }'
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
  local config verb _
  config="$(GIT_NO_LAZY_FETCH=1 git -C "$SESSION_CWD" show "$1:.agentic-workflow/hooks.json" 2> /dev/null)" || return 1
  while read -r verb _; do
    # `repo` keeps the exception at home: a fork's main carries the same file.
    printf '%s' "$config" | jq -e --arg c "gh pr $verb" --arg t "$2" '
      .version == 1 and (.externalWriteGuard | (.repo | ascii_downcase) == $t
        and (.allowUnattended | type == "array" and any(.[]; . == $c)))' > /dev/null 2>&1 || return 1
  done <<< "$3"
  return 0
}

# 0 only when every gated gh command of the call targets one repo of this checkout, and that repo's base branch allows it.
repo_allows_unattended() {
  local calls want target="" ref found=1 r s only="" resolved
  # These two change what gh takes for a repo or a host. Named in the command, the hook can't follow them.
  case "$COMMAND" in *GH_REPO*|*GH_HOST*) return 1 ;; esac
  case "${GH_HOST:-github.com}" in github.com) ;; *) return 1 ;; esac
  SESSION_CWD="$(printf '%s' "$INPUT" | jq -r '.cwd // empty' 2> /dev/null)"
  [ -n "$SESSION_CWD" ] || SESSION_CWD="$PWD"
  calls="$(printf '%s\n' "$COMMAND" | parse_gh_calls)" || return 1
  [ -n "$calls" ] || return 1
  case "$calls" in *refuse*) return 1 ;; esac
  # The one repo of this checkout's remotes, or "?" when they name more than one or one the hook can't read.
  while IFS= read -r r; do
    [ -n "$r" ] || continue
    s="$(remote_slug "$(git -C "$SESSION_CWD" remote get-url "$r" 2> /dev/null)")"
    if [ -z "$s" ] || { [ -n "$only" ] && [ "$only" != "$s" ]; }; then only="?"; else only="$s"; fi
  done <<< "$(git -C "$SESSION_CWD" remote 2> /dev/null)"
  while read -r _ want; do
    if [ "$want" = - ]; then
      # gh picks the repo itself here: from GH_REPO, `gh repo set-default`, or the remotes.
      resolved="$(git -C "$SESSION_CWD" config --get-regexp '^remote\..*\.gh-resolved$' 2> /dev/null | awk '$2 != "base"')"
      [ -z "${GH_REPO:-}" ] && [ -z "$resolved" ] && [ -n "$only" ] && [ "$only" != "?" ] || return 1
      want="$only"
    fi
    if [ -n "$target" ] && [ "$target" != "$want" ]; then return 1; fi
    target="$want"
  done <<< "$calls"
  # Several remotes may point at the repo. One that was never fetched says nothing; every other one must allow the calls.
  while IFS= read -r r; do
    [ -n "$r" ] || continue
    [ "$(remote_slug "$(git -C "$SESSION_CWD" remote get-url "$r" 2> /dev/null)")" = "$target" ] || continue
    ref="$(base_ref "$r")" || continue
    ref_allows "$ref" "$target" "$calls" || return 1
    found=0
  done <<< "$(git -C "$SESSION_CWD" remote 2> /dev/null)"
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
    REASON="This turn auto-continued without the user — external writes (merge/PR comments/reviews/Linear/Slack) need the user's own turn first"
    if [ "$TOOL_NAME" = Bash ]; then
      repo_allows_unattended && allow
      REASON="$REASON, unless .agentic-workflow/hooks.json on the repo's base branch allows it for that repo; then write a plain command: gh with -R owner/name, no variables, \$(...) or heredoc, long text through --body-file"
    fi
    deny "$REASON."
  fi
fi

allow
