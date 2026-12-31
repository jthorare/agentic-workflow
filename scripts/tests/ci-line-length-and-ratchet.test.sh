#!/usr/bin/env bash
# Unit tests for scripts/ci/check-line-length-diff.mjs and scripts/ci/check-editorconfig-ratchet.mjs.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
node "$HERE/ci-line-length-and-ratchet.unit.mjs"
