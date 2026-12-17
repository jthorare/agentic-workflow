#!/usr/bin/env bash
# gate-evidence-aside.sh: move the evidence file an earlier run left, so it can't close a gate item of this run
# (issue #5286).
#
#   gate-evidence-aside.sh <evidence-dir> <id>...
#
# gate-close.sh closes a `fixed` item on a file at `<evidence-dir>/<id>.md`. A file from an earlier run looks the
# same: the output of a fix that failed verification, or the baseline of a run from before `<id>-baseline.md`
# existed. An implementer that reports `fixed` and runs nothing would then close the item on it.
#
# For each <id>, `<evidence-dir>/<id>.md` moves to `<evidence-dir>/<id>.prev-<n>.md`, with the first free <n> from 1.
# Nothing is deleted and nothing is overwritten. `<id>-baseline.md` stays where it is.
# Pass only the ids /addressReview is about to dispatch. Never pass a `resolve_only` item: its saved file is the
# evidence its reply names.
#
# Prints `moved <from> <to>` per file it moved. An id with no file prints nothing.
# Exit: 0 ok, 1 a move failed, 2 usage (also an id with a slash, or `.` or `..`). Bash 3.2 safe.
set -u

if [ "$#" -lt 2 ] || [ -z "$1" ]; then
  echo "usage: gate-evidence-aside.sh <evidence-dir> <id>..." >&2
  exit 2
fi
dir="${1%/}"
shift
for id in "$@"; do
  case "$id" in
    "" | . | .. | */*) echo "gate-evidence-aside: not a finding id: '$id'" >&2; exit 2 ;;
  esac
done

rc=0
for id in "$@"; do
  from="$dir/$id.md"
  if [ ! -e "$from" ] && [ ! -L "$from" ]; then continue; fi
  n=1
  while [ -e "$dir/$id.prev-$n.md" ] || [ -L "$dir/$id.prev-$n.md" ]; do n=$((n + 1)); done
  to="$dir/$id.prev-$n.md"
  if mv -- "$from" "$to"; then
    printf 'moved %s %s\n' "$from" "$to"
  else
    echo "gate-evidence-aside: could not move $from" >&2
    rc=1
  fi
done
exit "$rc"
