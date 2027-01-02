#!/usr/bin/env bash
# scripts/ci/affected-tests.sh — which test projects a change can reach, for shell callers: scripts/main-watch.sh,
# scripts/ci/test-branch.sh and scripts/verify-changed.sh source it. scripts/ci/affected-projects.mjs beside it decides (needs node).
# The caller sets TREE, a checkout at the newer commit.
AFFECTED_PROJECTS="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/affected-projects.mjs"

# The test projects that the changes between two commits can reach, one directory a line.
affected() { # base head
  local files
  # a move changes the project it left too
  files=$(git -C "$TREE" diff --no-renames --name-only "$1" "$2") || return 1
  affected_from_files <<< "$files"
}

# The test projects that a newline-delimited list of repo-relative changed files (stdin or file $1) can reach,
# one sorted directory per line.
affected_from_files() { # [changed-files-path]
  if [ $# -ge 1 ]; then
    [ -f "$1" ] && [ -r "$1" ] || { echo "affected-tests: cannot read changed-files list: $1" >&2; return 1; }
  fi
  command -v node > /dev/null 2>&1 || { echo "affected-tests: node is required" >&2; return 1; }
  node "$AFFECTED_PROJECTS" --root "${TREE%/}" --files "${1:--}" --graph-only
}
