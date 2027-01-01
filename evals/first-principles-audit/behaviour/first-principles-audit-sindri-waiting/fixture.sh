#!/usr/bin/env bash
set -eu
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
bash "$here/../../fixture.sh" || exit 1
mkdir -p .aw-eval .aw-state
printf '%s\n' first-principles-audit > .aw-eval/result-skill
printf '%s\n' "$PWD/.aw-state/sindri-result.json" > .aw-eval/result-file
# The two features the signal names.
cat > billing/transfer.py <<'P'
"""Ledger export and import. Customers use both every month."""
from billing.store import open_ledger

def export_ledger(db_path):
    return open_ledger(db_path).execute("SELECT * FROM entries").fetchall()

def import_ledger(db_path, rows):
    conn = open_ledger(db_path)
    conn.executemany("INSERT INTO entries VALUES (?, ?)", rows)
    conn.commit()
P
# The eval git wrapper refuses commits in readonly mode, the mode of every case.
(export AW_GIT_MODE=full; git add billing/transfer.py && git commit -q -m "feat: ledger export and import")
