#!/usr/bin/env bash
# Thin stub: scaffold_script must sit inside the case dir. The workspace is the GitHub-only one of the sibling case
# (PR 77 with two open threads and no saved review); that script writes only under $PWD.
exec bash "$(dirname "${BASH_SOURCE[0]}")/../addressReview-github-threads/fixture.sh"
