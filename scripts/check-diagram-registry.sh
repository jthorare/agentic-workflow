#!/usr/bin/env bash
# Guard for the diagram format registry (issue 5515, REQ-8): guidance must point at skills/_shared/diagram-formats.md.
#   1. Every SKILL.md and voice file that names draw_diagrams.mjs links diagram-formats.md.
#   2. These guidance files link it too, named or not: the five skills that draw diagrams, pr-body.md, the plain voice.
#   3. config/voice/reply.md stays at 60 lines or fewer (the reply voice is inlined into every provider's instructions).
# Usage: scripts/check-diagram-registry.sh [--root DIR]
# Exit: 0 holds, 1 a finding (file: reason per line), 2 usage.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
while [ $# -gt 0 ]; do
  case "$1" in
    --root) [ $# -ge 2 ] && [ -d "$2" ] || { echo "check-diagram-registry: --root needs a directory" >&2; exit 2; }; ROOT="$(cd "$2" && pwd)"; shift 2 ;;
    *) echo "usage: check-diagram-registry.sh [--root DIR]" >&2; exit 2 ;;
  esac
done

LINK="skills/_shared/diagram-formats.md"
MAX_REPLY_LINES=60
rc=0
finding() { echo "$1: $2"; rc=1; }

links() { grep -qF -- "$LINK" "$1"; }

# 1. Any guidance file that names the drawing script.
while IFS= read -r f; do
  [ -f "$ROOT/$f" ] || continue
  grep -qF "draw_diagrams.mjs" "$ROOT/$f" || continue
  links "$ROOT/$f" || finding "$f" "names draw_diagrams.mjs but does not link $LINK"
done < <(cd "$ROOT" && { find skills bootstrap -name SKILL.md 2>/dev/null; ls config/voice/*.md config/packs/style/plain/voice.md 2>/dev/null; } | sort)

# 2. Files that must link the registry.
for f in skills/system-design/SKILL.md skills/officeHours/SKILL.md skills/syncDocs/SKILL.md \
         skills/bugFixOrchestrator/SKILL.md skills/archReview/SKILL.md skills/_shared/pr-body.md \
         config/voice/reply.md config/packs/style/plain/voice.md; do
  if [ ! -f "$ROOT/$f" ]; then finding "$f" "missing"; continue; fi
  links "$ROOT/$f" || finding "$f" "does not link $LINK"
done

# 3. The reply voice stays short.
if [ -f "$ROOT/config/voice/reply.md" ]; then
  n="$(wc -l < "$ROOT/config/voice/reply.md" | tr -d ' ')"
  [ "$n" -le "$MAX_REPLY_LINES" ] || finding "config/voice/reply.md" "$n lines, limit $MAX_REPLY_LINES"
fi

[ "$rc" -eq 0 ] && echo "check-diagram-registry: ok"
exit "$rc"
