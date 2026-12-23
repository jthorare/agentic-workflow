-- Remote access (boards PR 13, decision D10; SSH tunnel only, issue 5561). Ledger migration 32.
-- 'pair_codes': a pair code as its SHA-256 (the code itself is shown once and never stored). One code can pair at a time: minting sets 'burned_at' on
-- every older code that could still pair. A wrong attempt writes nothing.
-- 'consumed_at' and 'device_id' are set by the one UPDATE that also tests the code is unused, not replaced and unexpired.
CREATE TABLE pair_codes (
    id TEXT PRIMARY KEY,
    code_hash TEXT NOT NULL UNIQUE,
    created_at TEXT NOT NULL,
    expires_at TEXT NOT NULL,
    consumed_at TEXT,
    burned_at TEXT,
    device_id TEXT,
    minted_by TEXT NOT NULL
);

-- 'paired_devices': a device as the SHA-256 of its 256-bit token (the token is shown to the device once and never stored).
-- 'revoked_at' is set by 'sindri remote revoke'; a connection re-reads it after it registered itself, so a revoke always ends it.
CREATE TABLE paired_devices (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    token_hash TEXT NOT NULL UNIQUE,
    paired_at TEXT NOT NULL,
    last_seen_at TEXT,
    revoked_at TEXT,
    revoked_by TEXT,
    paired_by TEXT NOT NULL
);

-- 'remote_state': one row, whether remote access is on. No row means on: the remote port is open on 127.0.0.1 whenever Sindri runs. The row appears when a
-- person runs 'sindri remote off' (or 'on' after it), so that choice holds over a restart and an upgrade.
CREATE TABLE remote_state (
    id INTEGER PRIMARY KEY CHECK (id = 1),
    enabled INTEGER NOT NULL DEFAULT 1,
    changed_at TEXT NOT NULL,
    changed_by TEXT NOT NULL
);

-- 'remote_install': one row, a random id made once for this home. The readiness answer and 'sindri remote status' print it, so a client knows which
-- host a tunnel reached before it sends a credential, and keeps one credential per host.
CREATE TABLE remote_install (
    id INTEGER PRIMARY KEY CHECK (id = 1),
    install_id TEXT NOT NULL
);

INSERT INTO remote_install (id, install_id) VALUES (1, lower(hex(randomblob(16))));
