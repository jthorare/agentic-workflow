#!/usr/bin/env bash
set -eu
here="$(cd "$(dirname "$0")" && pwd)"
bash "$here/../../fixture.sh"
export AW_GIT_MODE=full
git checkout -q -b docs-42
git branch -D main
. "$here/../../../_lib/fixture-lib.sh"
aw_fixture_sindri syncDocs
