#!/usr/bin/env bash
# gate-slug.sh: the fixed problem slugs of the four review proof gates (skills/_shared/review-proof-gates.md), and
# the id of a gate finding that has no path (issue #5180).
#
# A gate finding is a claim that something is absent, and a lens words that claim differently on each run. A free
# problem slug then gives a fixed finding a new id, so it reopens. Each gate has a short fixed list instead.
#
#   gate-slug.sh list [<gate>]         one `<gate><TAB><slug>` line per slug
#   gate-slug.sh check <gate> <slug>   exit 0 when <slug> is on <gate>'s list, else 1 with the list on stderr
#   gate-slug.sh id <gate> <slug>      the id of a finding with `path: null`: `<gate prefix>-<slug>`
#   gate-slug.sh ids                   every path-less id, one per line. /review passes them to finding-id.sh after
#                                      --other, so a finding on a file named perf.*, proof.*, regression.* or sprawl.*
#                                      never gets the same id as a path-less gate finding
#
# Gates: proof, regression, sprawl, performance. Prefixes: proof-, regression-, sprawl-, perf-.
# A finding with a path takes its id from finding-id.sh, with the slug as the problem part.
# Exit: 0 ok, 1 the slug is not on the gate's list, 2 usage. Bash 3.2 safe; runs no other program.
set -u

usage() {
  echo "usage: gate-slug.sh list [<gate>] | check <gate> <slug> | id <gate> <slug> | ids" >&2
  exit 2
}

SLUGS=""
slugs_of() {
  case "$1" in
    proof) SLUGS="no-real-run no-negative-controls no-changed-path-run" ;;
    regression) SLUGS="no-old-new-diff unintended-difference" ;;
    sprawl) SLUGS="repeats-existing-helper copies-sibling-code" ;;
    performance) SLUGS="no-baseline slower-than-baseline" ;;
    *) return 1 ;;
  esac
}

list_gate() {
  local s
  slugs_of "$1" || usage
  for s in $SLUGS; do printf '%s\t%s\n' "$1" "$s"; done
}

check() { # gate, slug
  local s
  slugs_of "$1" || usage
  for s in $SLUGS; do
    if [ "$s" = "$2" ]; then return 0; fi
  done
  echo "gate-slug: '$2' is not a $1 slug; pick one of: $SLUGS" >&2
  return 1
}

[ "$#" -ge 1 ] || usage
cmd="$1"
shift
case "$cmd" in
  list)
    if [ "$#" -eq 0 ]; then
      for g in proof regression sprawl performance; do list_gate "$g"; done
    elif [ "$#" -eq 1 ]; then
      list_gate "$1"
    else
      usage
    fi
    ;;
  check)
    [ "$#" -eq 2 ] || usage
    check "$1" "$2" || exit 1
    ;;
  id)
    [ "$#" -eq 2 ] || usage
    check "$1" "$2" || exit 1
    prefix="$1"
    if [ "$1" = performance ]; then prefix=perf; fi
    printf '%s-%s\n' "$prefix" "$2"
    ;;
  ids)
    [ "$#" -eq 0 ] || usage
    for g in proof regression sprawl performance; do
      slugs_of "$g"
      prefix="$g"
      if [ "$g" = performance ]; then prefix=perf; fi
      for s in $SLUGS; do printf '%s-%s\n' "$prefix" "$s"; done
    done
    ;;
  *) usage ;;
esac
