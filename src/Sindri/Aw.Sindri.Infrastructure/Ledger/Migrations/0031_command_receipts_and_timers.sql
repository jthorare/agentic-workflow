-- Issue 5555: a command_gate receipt is written before the process starts, so a crash shows 'unknown_interrupted'; a scheduled timer is one agent's wake-up.
CREATE TABLE command_gate_receipts (
    id           TEXT PRIMARY KEY,
    run_id       TEXT NOT NULL,
    node_id      TEXT NOT NULL,
    item_index   INTEGER NOT NULL,
    command_hash TEXT NOT NULL,
    command_text TEXT NOT NULL,
    cwd          TEXT NOT NULL,
    status       TEXT NOT NULL CHECK (status IN ('started', 'succeeded', 'failed', 'timed_out', 'unknown_interrupted')),
    exit_code    INTEGER,
    started_at   TEXT NOT NULL,
    ended_at     TEXT,
    UNIQUE (run_id, node_id, item_index)
);
CREATE TABLE scheduled_timers (
    id         TEXT PRIMARY KEY,
    run_id     TEXT NOT NULL,
    node_id    TEXT NOT NULL,
    item_index INTEGER NOT NULL,
    idem_key   TEXT NOT NULL,
    note       TEXT NOT NULL,
    fire_at    TEXT NOT NULL,
    state      TEXT NOT NULL CHECK (state IN ('armed', 'fired', 'prompted', 'resumed', 'recorded', 'failed')),
    launch_id  TEXT NOT NULL,
    armed_by   TEXT NOT NULL,
    detail     TEXT,
    created_at TEXT NOT NULL,
    UNIQUE (run_id, node_id, item_index, idem_key)
);
CREATE INDEX scheduled_timers_armed ON scheduled_timers (launch_id) WHERE state = 'armed';
