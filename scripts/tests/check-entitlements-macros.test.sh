#!/usr/bin/env bash
# The simulator signs the plist as written. A raw MSBuild property becomes a literal group name.
set -euo pipefail
cd "$(dirname "$0")/../.."

check_entitlements() {
  local status
  if git grep -n -E '\$\([^)]+\)' -- '*.entitlements'; then
    echo "Remove the simulator keychain-access-groups override or expand macros at build time." >&2
    return 1
  else
    status=$?
    if [ "$status" -ne 1 ]; then return "$status"; fi
  fi
}

fixture=$(mktemp -d)
trap 'rm -rf "$fixture"' EXIT
(
  cd "$fixture"
  git init -q
  printf '%s\n' '<dict>' '<string>$(AppIdentifierPrefix)</string>' '</dict>' > example.entitlements
  git add example.entitlements
  if output=$(check_entitlements 2>&1); then
    echo "Expected the raw property to fail" >&2
    exit 1
  fi
  grep -Fq 'example.entitlements:2:' <<<"$output"
  grep -Fq 'expand macros at build time' <<<"$output"
  echo '<dict/>' > example.entitlements
  check_entitlements
)
check_entitlements
