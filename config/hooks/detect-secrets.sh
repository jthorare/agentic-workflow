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
      if [ -f "$f" ]; then . "$f" && aw_failopen detect-secrets "$@"; exit 0; fi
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
  echo "BLOCKED: detect-secrets could not check the command: $1 failed." >&2
  echo "Suggestion: ask the person to run \`$probe\` in their own terminal, because your shell is blocked. It must answer ok; if it doesn't, fix PATH or the tool, then try again." >&2
  exit 2
}

# PreToolUse hook: Aggressive secret detection in bash commands
# Exit 2 = deny, Exit 0 = allow. A deny prints its reason on stderr: Claude Code shows only stderr on exit 2 (the adapters join stdout and stderr).

INPUT=$(cat) || unreadable cat
COMMAND=$(printf '%s\n' "$INPUT" | jq -r '.tool_input.command // empty' 2>/dev/null) || true
# No command to check: log why when the payload itself was unreadable.
if [ -z "$COMMAND" ]; then
  failopen input "$INPUT" '.tool_name == "Bash"'
  exit 0
fi

# In the C locale \s is ASCII only. Make every other space a UTF-8 locale counted (no-break space, U+2000 and so on) a plain one.
WIDE_SPACE=$'\xc2\xa0|\xe1\x9a\x80|\xe2\x80[\x80-\x8a\xa8\xa9\xaf]|\xe2\x81\x9f|\xe3\x80\x80'
COMMAND=$(printf '%s\n' "$COMMAND" | sed -E "s/$WIDE_SPACE/ /g") || unreadable sed

# found <grep options> <pattern>: true when the command matches. A grep that fails blocks the command.
# grep -c reads all of its input. A grep that stops at the first match can end the pipe early (141), and the hook would
# then say that grep failed. No <<<: bash writes a temp file for it, and a failed write reads as "no secret".
found() {
  local n rc=0
  n="$(printf '%s\n' "$COMMAND" | grep -c "$@")" || rc=$?
  [ "$rc" -le 1 ] || unreadable grep
  return "$rc"
}

# AWS access keys (AKIA for permanent, ASIA for STS temporary credentials)
if found -E 'A(KIA|SIA)[0-9A-Z]{16}'; then
  echo "BLOCKED: Detected what appears to be an AWS access key." >&2
  echo "Suggestion: Store AWS credentials in ~/.aws/credentials or use environment variables from .env files." >&2
  exit 2
fi

# GitHub tokens (ghp_, gho_, ghs_, ghu_, ghr_ prefixes and fine-grained PATs)
if found -E '(gh[posur]_[A-Za-z0-9_]{36,}|github_pat_[A-Za-z0-9_]{22,})'; then
  echo "BLOCKED: Detected what appears to be a GitHub token." >&2
  echo "Suggestion: Use 'gh auth login' or store tokens in .env files, not in commands." >&2
  exit 2
fi

# Bearer tokens in curl headers
if found -E 'curl\s+.*(-H|--header)\s+.*[Bb]earer\s+[A-Za-z0-9._/+=-]{20,}'; then
  echo "BLOCKED: Detected a Bearer token in a curl command." >&2
  echo "Suggestion: Store tokens in environment variables and reference them as \$TOKEN." >&2
  exit 2
fi

# Secret assignments with high-entropy values (>20 chars) — case-insensitive
if found -iE "(export\s+)?(API_KEY|SECRET|TOKEN|PASSWORD|PRIVATE_KEY|ACCESS_KEY|SECRET_KEY)\s*=\s*['\"]?[A-Za-z0-9+/=_.,-]{20,}"; then
  echo "BLOCKED: Detected a secret being assigned in a command." >&2
  echo "Suggestion: Store secrets in .env files or a secrets manager, not inline in commands." >&2
  exit 2
fi

exit 0
