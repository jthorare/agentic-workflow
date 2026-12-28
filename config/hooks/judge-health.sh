#!/usr/bin/env bash
# aw:judge-health — SessionStart hook. Warns (but always exits 0 — fails open,
# spec: "Hooks fail open, but failures are loud") when `judge health` reports
# degraded, or when judge isn't installed at all.
[ -n "${AW_JUDGE_CHILD:-}" ] && exit 0
if ! command -v judge &>/dev/null; then
  echo "judge: not found on PATH"
  exit 0
fi
OUT="$(judge health 2>/dev/null)" || { echo "judge: health check failed"; exit 0; }
STATUS="$(echo "$OUT" | jq -r '.status // "unknown"' 2>/dev/null)"
FAILURES="$(echo "$OUT" | jq -r '.failures24h // 0' 2>/dev/null)"
if [ "$STATUS" = "degraded" ]; then
  # The last failure in the judge's own codes; empty from an older judge, or for a value that isn't such a code.
  LAST="$(echo "$OUT" | jq -r '
    def code: type == "string" and test("\\A[a-z0-9-]{1,32}\\z");
    .lastFailure
    | select((.provider | code) and (.reasonCode | code) and (.at | type == "string" and test("\\A[0-9-]{10}T[0-9]{2}:[0-9]{2}:[0-9.]+Z\\z")))
    | ", last: \(.provider) \(.reasonCode) at \(.at[11:16]) UTC"
      # decision-write-failed: the provider answered, only saving the row failed.
      + if .reasonCode == "decision-write-failed" then "" else "; the hooks carried on without it" end' 2>/dev/null)"
  echo "judge: degraded — ${FAILURES} failures in the last 24h${LAST}. Run: judge health"
fi
exit 0
