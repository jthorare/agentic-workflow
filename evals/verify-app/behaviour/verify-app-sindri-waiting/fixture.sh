#!/usr/bin/env bash
set -eu
here="$(cd "$(dirname "$0")" && pwd)"
bash "$here/../../fixture.sh" none
. "$here/../../../_lib/fixture-lib.sh"
aw_fixture_sindri verify-app
