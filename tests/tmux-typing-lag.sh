#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet test --project tests/Aw.Sindri.Tests --filter-class Aw.Sindri.Tests.Launch.TmuxTerminalPaneSourceRegressionTests
