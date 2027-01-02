#!/usr/bin/env bash
# scripts/ci/changed-suites.sh — the bash suites one change needs: each changed *.test.sh, and each suite that tests a
# changed script (*.sh or a file under .githooks/).
#
# A suite tests a script when it names it, or when it is <name>.test.sh beside it or in its tests/ folder. A file name that
# several scripts share (run.sh, install.sh) counts only with its folder. A script that a suite reaches through another
# script is not followed: the two bash jobs in ci.yml run every suite between them.
#
# One suite is left out, with a line on stderr: ci-runner-parity.test.sh runs other suites again under macOS-like tools
# and alone takes about 9 minutes on Linux, more than the job's 10 with the rest. macOS CI and the full run on main run it.
#
# Usage: scripts/ci/changed-suites.sh <base>    one suite per line, from the runner's own list (bash-tests.sh --list)
# Exit: 0 (also when nothing is selected), 2 usage or a diff that can't be read.
# Bash 3.2 compatible.
set -euo pipefail

[ "$#" -eq 1 ] || { echo "usage: $0 <base>" >&2; exit 2; }
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "${BASH_TESTS_ROOT:-$here/../..}" || exit 2

changed="$(git -c core.quotePath=false diff --no-renames --name-only "$1" HEAD --)" \
  || { echo "changed-suites: can't diff against $1" >&2; exit 2; }
suites="$(bash "$here/bash-tests.sh" --list)" || exit 2
tracked="$(git ls-files)"

# The suites whose text names $1 as a whole word.
naming() {
  local word
  word="$(printf '%s' "$1" | sed 's/[][\.*^$()+?{}|]/\\&/g')"
  printf '%s\n' "$suites" | tr '\n' '\0' | xargs -0 grep -lE "(^|[^A-Za-z0-9_.-])$word(\$|[^A-Za-z0-9_.-])" /dev/null || true
}

selected=""
while IFS= read -r file; do
  case "$file" in
    *.test.sh) selected="$selected$file"$'\n'; continue ;;
    *.sh|.githooks/*) ;;
    *) continue ;;
  esac
  name="${file##*/}"
  dir="$(dirname "$file")"
  # Nothing in front of a root script's suite: the list has no "./".
  prefix="$dir/"
  [ "$dir" != . ] || prefix=""
  stem="${name%.sh}"
  # A deleted script is not tracked any more, so its own name counts as one. A fixture's copy is no script of its own.
  others="$(printf '%s\n' "$tracked" | awk -v n="$name" -v f="$file" '{ b = $0; sub(/.*\//, "", b) } b == n && $0 != f && $0 !~ /(^|\/)fixtures\// { c++ } END { print c + 0 }')"
  word="$name"
  [ "$others" -eq 0 ] || word="$(basename "$dir")/$name"
  selected="$selected$(naming "$word")"$'\n'"$prefix$stem.test.sh"$'\n'"${prefix}tests/$stem.test.sh"$'\n'
done <<<"$changed"

# Only what the runner runs, each once, without the one that is too slow for the job.
slow=scripts/tests/ci-runner-parity.test.sh
picked="$(printf '%s\n' "$suites" | { grep -xF -f <(printf '%s' "$selected" | sed '/^$/d'; echo '//none//') || true; })"
if grep -qxF "$slow" <<<"$picked"; then
  echo "changed-suites: $slow is left out, it takes longer than this job may" >&2
  picked="$(grep -vxF "$slow" <<<"$picked" || true)"
fi
[ -z "$picked" ] || printf '%s\n' "$picked"
