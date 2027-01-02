#!/usr/bin/env bash
# scripts/ci/solution-filter.sh — write a solution filter (.slnf) of AgenticWorkflow.slnx, so that one `dotnet build` or
# `dotnet test` runs some projects side by side. CI uses it for the test projects a pull request can reach.
#
# Usage: scripts/ci/solution-filter.sh <out.slnf> <project folder>...   (run it from the repo root; the folder of out.slnf must exist)
# Exit: 0 written, 2 usage, a folder without exactly one .csproj, or a project that isn't in the solution.
set -euo pipefail
[ $# -ge 2 ] || { echo "usage: solution-filter.sh <out.slnf> <project folder>..." >&2; exit 2; }
out="$1"; shift
solution=AgenticWorkflow.slnx
projects=()
for dir in "$@"; do
  found=("${dir%/}"/*.csproj)
  [ "${#found[@]}" = 1 ] && [ -f "${found[0]}" ] || { echo "solution-filter: $dir has not exactly one .csproj" >&2; exit 2; }
  grep -qF "Path=\"${found[0]}\"" "$solution" || { echo "solution-filter: ${found[0]} is not in $solution" >&2; exit 2; }
  projects+=("${found[0]}")
done
# A filter names its solution relative to itself, and its projects relative to the solution.
jq -n --arg path "$PWD/$solution" '{solution: {path: $path, projects: ($ARGS.positional | unique)}}' --args "${projects[@]}" > "$out"
