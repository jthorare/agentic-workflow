#!/usr/bin/env bash
# Pick the verification pack that goes with a PR (issue 5000).
#
#   evidence-select.sh pick --root <dir>
#       Print the newest run folder under <dir>. This is the rule review, shipRelease and bugHunt had inline
#       (`ls -1dt "$AW_DIR/verification/"*/ | head -1`), moved here unchanged: it does not look at which PR the pack proves.
set -uo pipefail

usage() { echo "usage: evidence-select.sh pick --root <dir>" >&2; exit 2; }

cmd="${1:-}"; [ $# -gt 0 ] && shift
case "$cmd" in
  pick)
    root=""
    while [ $# -gt 0 ]; do
      case "$1" in
        --root) root="${2:-}"; shift; [ $# -eq 0 ] || shift ;;
        --pr | --branch | --head) shift; [ $# -eq 0 ] || shift ;;
        *) usage ;;
      esac
    done
    [ -n "$root" ] || usage
    [ -d "$root" ] || exit 0
    found="$(ls -1dt "$root"/*/ 2>/dev/null | head -1)"
    [ -z "$found" ] || printf '%s\n' "${found%/}"
    ;;
  *) usage ;;
esac
