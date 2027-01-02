#!/usr/bin/env bash
# scripts/ci/format-pr.sh — the .NET format check of a pull request: only the C# files it adds or changes, through
# scripts/format-touched.sh. That script runs once per project and loads each one again, so a change over more than
# FORMAT_PR_PROJECTS projects (default 8) gets the whole solution's check, as does every 6 hours main (main-watch.yml).
#
# Usage: scripts/ci/format-pr.sh <base commit>   (run it from the repo root, with the packages restored)
# Exit: 0 clean, 1 a finding, 2 usage or a diff that can't be read.
set -euo pipefail
[ $# = 1 ] && [ -n "$1" ] || { echo "usage: format-pr.sh <base commit>" >&2; exit 2; }
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
changed="$(git -c core.quotePath=false diff --no-renames --diff-filter=AM --name-only "$1" HEAD -- '*.cs' ':!spikes' ':!tests/fixtures')" || exit 2
files=() dirs=""
while IFS= read -r file; do
  [ -n "$file" ] || continue
  dir="$(dirname "$file")"
  while [ "$dir" != . ] && ! compgen -G "$dir/*.csproj" > /dev/null; do dir="$(dirname "$dir")"; done
  # The solution's check doesn't read a file that no project compiles either.
  if [ "$dir" = . ]; then echo "format-pr: in no project, not checked: $file"; continue; fi
  files+=("$file") dirs+="$dir"$'\n'
done <<<"$changed"
[ "${#files[@]}" -gt 0 ] || { echo "format-pr: no C# file to check"; exit 0; }
count="$(printf '%s' "$dirs" | sort -u | wc -l | tr -d ' ')"
echo "format-pr: ${#files[@]} files in $count projects"
if [ "$count" -gt "${FORMAT_PR_PROJECTS:-8}" ]; then
  exec dotnet format AgenticWorkflow.slnx --verify-no-changes -v q
fi
exec bash "$HERE/../format-touched.sh" "${files[@]}"
