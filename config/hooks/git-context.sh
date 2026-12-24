#!/usr/bin/env bash
# SessionStart hook: Inject recent git context
# Outputs context to stdout for Claude to see.
# Note: set -euo pipefail intentionally omitted — this hook is informational only
# and must always exit 0 even when run outside a git repository.

echo "=== Git Context ==="

BRANCH=$(git branch --show-current 2>/dev/null || echo "(detached)")
echo "Branch: $BRANCH"

echo ""
echo "Recent commits:"
git log --oneline -5 2>/dev/null || echo "(no commits)"

echo ""
echo "Working tree status:"
git status --short 2>/dev/null || echo "(not a git repo)"

# The repo's command catalog (#4221): one pointer line, counting the repo's own entries, when it has one. Fails open and
# stays cheap: outside a repo, without jq, or with a missing file or one that isn't JSON it prints nothing (one jq call).
AW_CATALOG_TOP=$(git rev-parse --show-toplevel 2>/dev/null)
if [ -n "$AW_CATALOG_TOP" ] && [ -f "$AW_CATALOG_TOP/.agentic-workflow/commands.json" ] && command -v jq >/dev/null 2>&1; then
  AW_CATALOG_N=$(jq -r 'if (.entries | type) == "array" then .entries | length else empty end' "$AW_CATALOG_TOP/.agentic-workflow/commands.json" 2>/dev/null)
  case "$AW_CATALOG_N" in
    "" | 0 | *[!0-9]*) ;;
    *) echo ""; echo "Commands: $AW_CATALOG_N in .agentic-workflow/commands.json; find one with: aw-commands search <words>" ;;
  esac
fi

# A team's handoff note (#6077): after a compaction nothing else points the session to it. Only where teams work (the
# checkout has docs/teams/handoff.md). The path and the age, never the text: old text must not look like an order.
if [ -n "$AW_CATALOG_TOP" ] && [ -f "$AW_CATALOG_TOP/docs/teams/handoff.md" ]; then
  for TEAM in linux mac work; do
    NOTE="${AW_STATE_DIR:-$HOME/.agentic-workflow}/teams/$TEAM/handoff.md"
    [ -f "$NOTE" ] || continue
    CHANGED=$(stat -c %Y "$NOTE" 2>/dev/null || stat -f %m "$NOTE" 2>/dev/null)   # GNU first, then macOS
    case "$CHANGED" in
      "" | *[!0-9]*) AGE="age unknown" ;;
      *)
        MIN=$((($(date +%s) - CHANGED) / 60))
        if [ "$MIN" -lt 60 ]; then AGE="changed $MIN min ago"
        elif [ "$MIN" -lt 1440 ]; then AGE="changed $((MIN / 60)) h $((MIN % 60)) min ago"
        else AGE="changed $((MIN / 1440)) d ago"
        fi ;;
    esac
    echo ""
    echo "Team handoff note: $NOTE ($AGE)"
    echo "If you lead this team, read it first and check it against git and GitHub."
  done
fi
exit 0
