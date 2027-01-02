#!/usr/bin/env bash
# Run from the checkout root, under the shared QA lock. Keep the project outside the solution.
set -euo pipefail
[[ "$(uname -s)" == Darwin ]] || { echo 'Requires macOS with a GUI session' >&2; exit 1; }
fixture="$(cd "$(dirname "$0")" && pwd -P)"
export CaptureRoot="$(git rev-parse --show-toplevel)"
work="$(mktemp -d /private/tmp/connections-5223.XXXXXX)"
echo "Native frames and temporary project: $work"
cp "$fixture/Capture.csproj.txt" "$work/Capture.csproj"
cp "$fixture/Program.cs.txt" "$work/Program.cs"
dotnet build "$work/Capture.csproj" --verbosity quiet
mkdir "$work/home"
for variant in mixed multiple; do
    HOME="$work/home" AW_STATE_DIR="$work/home/aw" AW_SINDRI_HOME="$work/home/sindri" \
        dotnet "$work/bin/Debug/net10.0/Aw.Sindri.Ui.Frames.Workflows.Tests.dll" "$work" "$variant"
done
(cd "$work" && shasum -a 256 -c "$fixture/SHA256SUMS")
