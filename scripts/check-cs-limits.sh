#!/usr/bin/env bash
# The size limits that stop a build, in seconds and without one: CA1502 (complexity, CodeMetricsConfig.txt), MA0051 (method
# lines, .editorconfig), AW1006 (parameters) and AW1005 (file lines, both src/Aw.Analyzers/AwDiagnostics.cs; not in tests/).
# The numbers are read from those files of REPO_DIR.
# Usage: scripts/check-cs-limits.sh [--changed [--base REF]] [REPO_DIR]    (default: every tracked .cs of this repo)
#   --changed   only files changed since the merge base with REF (default origin/main), also uncommitted and untracked
# It reads tokens, not the compiler's model, and prefers to miss. It does not see: `&` and `|` on bools (CA1502 counts
# them), MA0051's 40-statement limit, top-level statements, branches in attributes, what a Debug build skips (under `#if`
# only DEBUG and TRACE count as defined, so a platform symbol counts as undefined, and an `#if` with NET* or an
# expression is not read at all), and whether
# a method implements an interface from outside the repo (AW1006 skips `override`, `partial` and explicit implementations),
# and suppressions other than `#pragma warning disable` ([SuppressMessage], an .editorconfig ratchet entry).
# Like the analyzers, CA1502 does not count switch-expression arms, `catch` or `??=`.
# Exit: 0 ok, 1 over a limit (one `file:line: RULE name count (limit)` line each on stderr), 2 usage, no node, or a file or
# git error.
set -uo pipefail
command -v node >/dev/null 2>&1 || { echo "check-cs-limits: node is not installed" >&2; exit 2; }
exec node "$(dirname "${BASH_SOURCE[0]}")/check-cs-limits.mjs" "$@"
