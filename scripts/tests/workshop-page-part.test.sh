#!/usr/bin/env bash
# The script that names the part of a running page (issue 7048), on a small model of a page. No browser and no package.
set -euo pipefail
exec node --test "$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/workshop-page-part.unit.mjs"
