#!/usr/bin/env bash
set -eu
here="$(cd "$(dirname "$0")" && pwd)"
bash "$here/../../fixture.sh"
mkdir -p tests/{lending,catalog}/returns
touch tests/{lending,catalog}/returns/test_returns.py
. "$here/../../../_lib/fixture-lib.sh"
aw_fixture_sindri testAudit
