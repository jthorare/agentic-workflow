#!/usr/bin/env bash
# scripts/ci/format-pr.sh — the .NET format check of a pull request: only the C# files it adds or changes, in one run through
# scripts/format-touched.sh --together. The whole solution's check runs when there is no base, when the change touches a file that
# sets the rules for every project, and with AW_CI_FULL_SOLUTION=1. On main it runs every 6 hours (main-watch.yml).
#
# Usage: scripts/ci/format-pr.sh <base commit, or an empty text>   (run it from the repo root, with the packages restored)
# Exit: 0 clean, 1 a finding, 2 usage or a diff that can't be read.
set -euo pipefail
[ $# = 1 ] || { echo "usage: format-pr.sh <base commit, or an empty text>" >&2; exit 2; }
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
whole() { echo "format-pr: the whole solution, $1"; exec dotnet format AgenticWorkflow.slnx --verify-no-changes -v q; }
[ -n "$1" ] || whole "because there is no base"
[ "${AW_CI_FULL_SOLUTION:-}" != 1 ] || whole "because AW_CI_FULL_SOLUTION is 1"
all="$(git -c core.quotePath=false diff --no-renames --name-only "$1" HEAD)" || exit 2
rules="$(grep -E '(^|/)(\.editorconfig|Directory\.[^/]*\.(props|targets))$|^(global\.json|BannedSymbols[^/]*\.txt|CodeMetricsConfig\.txt)$|^src/Aw\.Analyzers/|\.globalconfig$' <<<"$all" || true)"
[ -z "$rules" ] || whole "because of ${rules%%$'\n'*}"
changed="$(git -c core.quotePath=false diff --no-renames --diff-filter=AM --name-only "$1" HEAD -- '*.cs' ':!spikes' ':!tests/fixtures')" || exit 2
files=()
while IFS= read -r file; do
  [ -n "$file" ] || continue
  dir="$(dirname "$file")"
  while [ "$dir" != . ] && ! compgen -G "$dir/*.csproj" > /dev/null; do dir="$(dirname "$dir")"; done
  # The solution's check doesn't read a file that no project compiles either.
  if [ "$dir" = . ]; then echo "format-pr: in no project, not checked: $file"; continue; fi
  files+=("$file")
done <<<"$changed"
[ "${#files[@]}" -gt 0 ] || { echo "format-pr: no C# file to check"; exit 0; }
exec bash "$HERE/../format-touched.sh" --together "${files[@]}"
