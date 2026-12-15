#!/usr/bin/env bash
# Fixtures only. No model, network, real credentials or user transcripts.
set -eu
cd "$(dirname "$0")/../.."
python3 -I scripts/test_aw_evolution.py
if [ -d tests/evolution ]; then
  python3 -I -m unittest discover -s tests/evolution
fi
