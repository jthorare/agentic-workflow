#!/usr/bin/env bash
# AW1012 exceptions are exact type names. A rename is a new exception, even if the count stays flat.
set -euo pipefail
cd "$(dirname "$0")/../.."
export LC_ALL=C

# Compare with the PR base when available. A shallow checkout can still check the names and ordering.
base=$(git merge-base HEAD origin/main 2>/dev/null || git rev-parse --verify HEAD^ 2>/dev/null || true)
files=(tests/*.Tests/DuplicateTestFakes.txt)
for file in "${files[@]}"; do
  [ -f "$file" ] || continue
  sort -cu "$file"
  if grep -nvE '^Aw\.[[:alnum:]_.]+\.[[:alnum:]_]+$' "$file"; then
    echo "$file needs one fully qualified type per line" >&2
    exit 1
  fi
done
if [ -n "$base" ] && [ -n "$(git ls-tree -r --name-only "$base" -- tests | grep '/DuplicateTestFakes.txt$' || true)" ]; then
  for file in "${files[@]}"; do
    [ -f "$file" ] || continue
    added=$(comm -13 <(git show "$base:$file" 2>/dev/null | sort) "$file")
    if [ -n "$added" ]; then
      printf '%s: AW1012 baseline can only shrink. Use the shared fake for:\n%s\n' "$file" "$added" >&2
      exit 1
    fi
  done
fi
