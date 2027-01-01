#!/usr/bin/env bash
set -eu
# The same repo as the sindri-waiting case: only the prompt decides whether the skill may ask.
exec bash "$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/../first-principles-audit-sindri-waiting/fixture.sh"
