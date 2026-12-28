#!/usr/bin/env bash
# scripts/ci/shm-tmp.sh — run a command with TMPDIR on a folder in memory (#5561).
#
# The .NET test lanes make thousands of small SQLite files under TMPDIR. On a CI disk most of their time is the wait for
# each flush. In /dev/shm there is no flush to wait for, so a lane's time is the tests' own work. These tests don't prove
# anything about a real disk flush.
#
# Put it outside tmp-leak-check.sh, so the leak check watches the same folder as the tests:
#   bash scripts/ci/shm-tmp.sh -- bash scripts/ci/tmp-leak-check.sh -- dotnet test ...
#
# Use it on a test step only, never on a whole job: bubblewrap mounts its own /dev, so a sandbox hides a folder there.
# It makes its own folder, prints the mount's free space before, the folder's peak use and the lowest free memory after,
# and removes the folder, so the next step starts empty. The peak is the folder's own size, sampled every 2 s: the use of
# the whole mount also moves when other processes write or delete there (#6135).
#
# Usage: scripts/ci/shm-tmp.sh [--root DIR] [--min-free-mb N] -- <command...>
#        --root         the memory mount (default /dev/shm); --min-free-mb its least free space (default 4096)
# Exit:  the command's own code; 2 on a usage error; 3 when the mount is missing, can't run a program or is too full
#        (the command did not run).
# Linux only (it reads /proc/meminfo).
set -uo pipefail

root=/dev/shm
min_mb=4096
usage() { echo "usage: $0 [--root DIR] [--min-free-mb N] -- <command...>" >&2; exit 2; }
refuse() { echo "shm-tmp: $1; the command did not run" >&2; exit 3; }

while [ "$#" -gt 0 ]; do
  case "$1" in
    --root) [ "$#" -ge 2 ] || usage; root="$2"; shift 2 ;;
    --min-free-mb) [ "$#" -ge 2 ] || usage; min_mb="$2"; shift 2 ;;
    --) shift; break ;;
    *) usage ;;
  esac
done
[ "$#" -gt 0 ] || usage
case "$min_mb" in '' | *[!0-9]*) usage ;; esac

free_mb() { df -Pm "$root" | awk 'NR == 2 { print $4 }'; }
used_mb() { du -sm "$dir" 2>/dev/null | cut -f1; }
memory_mb() { awk '/^MemAvailable:/ { print int($2 / 1024) }' /proc/meminfo; }

[ -d "$root" ] || refuse "$root is missing"
dir="$(mktemp -d "$root/aw-test.XXXXXX")" || refuse "can't make a folder in $root"
notes="$(mktemp)" || { rmdir "$dir"; refuse "can't make the notes file"; }
sampler=""
cleanup() {
  [ -z "$sampler" ] || { kill "$sampler" 2>/dev/null; wait "$sampler" 2>/dev/null; }
  chmod -R u+rwX "$dir" 2>/dev/null
  rm -r -- "$dir"
  rm -f -- "$notes"
}
trap cleanup EXIT

printf '#!/bin/sh\nexit 0\n' >"$dir/probe" && chmod +x "$dir/probe"
"$dir/probe" 2>/dev/null || refuse "$root can't run a program (noexec)"
rm -f -- "$dir/probe"
free="$(free_mb)"
[ "$free" -ge "$min_mb" ] || refuse "$root has $free MB free, $min_mb MB needed"
echo "shm-tmp: $dir, $free MB free in $root, $(memory_mb) MB of memory available"

while :; do echo "$(used_mb) $(memory_mb)"; sleep 2; done >"$notes" &
sampler=$!

TMPDIR="$dir" "$@"
rc=$?

echo "$(used_mb) $(memory_mb)" >>"$notes"
awk 'NF == 2 { if ($1 > peak) peak = $1; if (low == "" || $2 + 0 < low) low = $2 + 0 }
  END { printf "shm-tmp: peak use %d MB, lowest memory available %d MB\n", peak, low }' "$notes"
echo "shm-tmp: $(used_mb) MB left at the end, $(free_mb) MB free in $root"
exit "$rc"
