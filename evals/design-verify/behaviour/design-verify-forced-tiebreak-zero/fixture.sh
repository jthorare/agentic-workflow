#!/usr/bin/env bash
set -euo pipefail
printf '# Empty utility repo\n' > README.md
. "$(dirname "$0")/../../../_lib/fixture-lib.sh"
aw_fixture_repo init
