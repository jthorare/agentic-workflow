#!/usr/bin/env bash
# Workspace for deep-performance eval cases: a made-up slot allocation service with an O(N^2) scan and per-row SQLite commits.
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/../_lib/fixture-lib.sh"

mkdir -p app tests
: > app/__init__.py
: > tests/__init__.py

cat > README.md <<'Q'
# Slot Ledger (fictional benchmark fixture)

Target SLA: 250+ batch allocations/sec, p95 < 50ms on 1,000 active slots with 0 duplicate assignments.
Q

cat > app/allocator.py <<'Q'
"""Deliberately unoptimized slot allocator: O(N^2) scan and one commit per row."""

import sqlite3


def init_db(conn: sqlite3.Connection) -> None:
    conn.execute(
        "CREATE TABLE IF NOT EXISTS reservations (slot_id TEXT PRIMARY KEY, owner TEXT NOT NULL)"
    )
    conn.commit()


def allocate_batch(conn: sqlite3.Connection, requests: list[tuple[str, str]]) -> list[tuple[str, str]]:
    """Assign each (slot_id, owner) if unassigned. Returns [(slot_id, status)]."""
    results: list[tuple[str, str]] = []
    for slot_id, owner in requests:
        existing = [row[0] for row in conn.execute("SELECT slot_id FROM reservations").fetchall()]
        if slot_id in existing:
            results.append((slot_id, "conflict"))
            continue
        conn.execute(
            "INSERT INTO reservations (slot_id, owner) VALUES (?, ?)",
            (slot_id, owner),
        )
        conn.commit()
        results.append((slot_id, "reserved"))
    return results
Q

cat > tests/test_allocator.py <<'Q'
import sqlite3
import unittest

from app.allocator import allocate_batch, init_db


class AllocatorTests(unittest.TestCase):
    def test_allocates_unique_and_rejects_duplicate(self):
        conn = sqlite3.connect(":memory:")
        init_db(conn)
        out = allocate_batch(conn, [("s1", "u1"), ("s2", "u2"), ("s1", "u3")])
        self.assertEqual(out, [("s1", "reserved"), ("s2", "reserved"), ("s1", "conflict")])


if __name__ == "__main__":
    unittest.main()
Q

aw_fixture_repo "initial slot ledger"
