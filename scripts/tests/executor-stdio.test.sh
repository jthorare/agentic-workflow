#!/usr/bin/env bash
# Exercise the actual worker with an isolated broker and HTTPS listener.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
project="$root/src/Executor/Aw.Executor.Host"
# dotnet leaves scratch dirs and debug pipes in TMPDIR, so this suite takes its own and removes it; a build server left running would write there again.
work="$(mktemp -d)"
trap 'rm -r -f "$work"' EXIT
export TMPDIR="$work"
dotnet build "$project" --nologo --disable-build-servers
python3 "$root/scripts/tests/fixtures/executor/transport.py" "$root/artifacts/bin/Aw.Executor.Host/debug/aw-executor-stdio"
