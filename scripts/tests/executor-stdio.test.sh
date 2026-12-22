#!/usr/bin/env bash
# Exercise the actual worker with an isolated broker and HTTPS listener.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
project="$root/src/Executor/Aw.Executor.Host"
dotnet build "$project" --nologo
python3 "$root/scripts/tests/fixtures/executor/transport.py" "$root/artifacts/bin/Aw.Executor.Host/debug/aw-executor-stdio"
