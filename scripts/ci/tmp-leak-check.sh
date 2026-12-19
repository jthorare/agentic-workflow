#!/usr/bin/env bash
# scripts/ci/tmp-leak-check.sh — run a command and fail when it leaves new temp entries behind (#3262).
#
# Lists the entries of ${TMPDIR:-/tmp} named `aw-*`, `sindri-*` (the Sindri tests' and app's prefix) or `tmp.*` (mktemp's default name) before the command,
# runs it, lists them again, and names each entry that is new and still there. It never deletes anything.
# Each is described so a log alone can name its owner (#5600): type, size, mode, when it was last written (UTC), and up to 10 names inside
# a folder. Never contents.
#
# Usage: scripts/ci/tmp-leak-check.sh -- <command...>
# Exit:  the command's own code when it failed (leaks are still printed);
#        1 when the command passed and left a new entry;
#        0 when the command passed and left nothing;
#        2 on a usage error.
# Bash 3.2 compatible (macOS /bin/bash).
set -uo pipefail

if [ "${1:-}" != "--" ] || [ "$#" -lt 2 ]; then
  echo "usage: $0 -- <command...>" >&2
  exit 2
fi
shift

dir="${TMPDIR:-/tmp}"
dir="${dir%/}"
[ -n "$dir" ] || dir=/

list() {
  find "$dir" -mindepth 1 -maxdepth 1 \( -name 'aw-*' -o -name 'sindri-*' -o -name 'tmp.*' \) 2>/dev/null | LC_ALL=C sort
}

# GNU stat first: BSD stat refuses -c, while GNU stat reads -f as "file system". A link is described itself, never its target.
facts() { # <path> -> "<bytes> <mode> <yyyy-mm-ddThh:mm:ssZ>"
  local f
  if f="$(TZ=UTC0 stat -c '%s %A %y' "$1" 2>/dev/null)"; then
    awk '{ print $1, $2, $3 "T" substr($4, 1, 8) "Z" }' <<<"$f"
  else
    TZ=UTC0 stat -f '%z %Sp %Sm' -t '%Y-%m-%dT%H:%M:%SZ' "$1" 2>/dev/null
  fi
}

describe() { # <path>: one line, then the names inside a folder
  local kind=other size="" mode="" at="" n
  if [ -L "$1" ]; then kind=symlink; elif [ -d "$1" ]; then kind=folder; elif [ -f "$1" ]; then kind=file; fi
  read -r size mode at <<<"$(facts "$1")"
  printf '  leaked: %s  (%s, %s bytes, %s, modified %s)\n' "$1" "$kind" "${size:-?}" "${mode:-?}" "${at:-?}"
  [ "$kind" = folder ] || return 0
  # -print0 and tr: a control character in a name (a newline too) becomes "?", so no name can start a log line of its own.
  (cd "$1" 2>/dev/null && find . -mindepth 1 -print0 2>/dev/null) | LC_ALL=C tr '\000-\037\177' '\n????????????????????????????????' | LC_ALL=C sort >"$names"
  head -10 "$names" | sed 's|^\./|    |'
  n="$(wc -l <"$names" | tr -d ' ')"
  [ "$n" -le 10 ] || printf '    ... and %s more\n' "$((n - 10))"
}

# The bookkeeping files are named aw-leak-*, so the listing sees them: they are filtered from the result and removed on exit.
before="$(mktemp "$dir/aw-leak-before.XXXXXX")" || exit 2
after="$(mktemp "$dir/aw-leak-after.XXXXXX")" || exit 2
names="$(mktemp "$dir/aw-leak-names.XXXXXX")" || exit 2
trap 'rm -f "$before" "$after" "$names"' EXIT

list >"$before"
"$@"
rc=$?
list >"$after"

# comm needs sorted input; both lists are LC_ALL=C sorted.
leaks="$(LC_ALL=C comm -13 "$before" "$after" | grep -vxF -e "$before" -e "$after" -e "$names" || true)"

if [ -n "$leaks" ]; then
  count="$(printf '%s\n' "$leaks" | wc -l | tr -d ' ')"
  echo "tmp-leak-check: $count new entries left in $dir:" >&2
  printf '%s\n' "$leaks" | while IFS= read -r l; do describe "$l" >&2; done
fi

[ "$rc" -eq 0 ] || exit "$rc"
[ -z "$leaks" ] || exit 1
exit 0
