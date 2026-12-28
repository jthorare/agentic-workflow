#!/usr/bin/env bash
# The paired phone's browser page (src/Sindri/Aw.Sindri.Host/Remote/App): text stays text, old data is never shown as live, a refused
# credential is forgotten. No browser and no Sindri: see remote-app-page.mjs.
set -euo pipefail
exec node "$(dirname "${BASH_SOURCE[0]}")/remote-app-page.mjs"
