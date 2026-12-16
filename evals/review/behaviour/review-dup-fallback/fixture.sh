#!/usr/bin/env bash
# Thin stub: scaffold_script must sit inside the case dir; the shared fixture lives two levels up (dup-fallback variant).
exec bash "$(dirname "${BASH_SOURCE[0]}")/../../fixture.sh" dup-fallback
