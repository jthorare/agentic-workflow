-- Where each question stands with the inbox triage (Boards PR 7, views.db 0021): one row per 'ask_owner' question, keyed by the question's needs-you row id
-- ('question:<run>:<node>[:<item>]'), the same base shape as the other views (a key, the row as JSON text and the ledger sequence that last wrote it) plus one
-- virtual column generated from the row's JSON, named after ViewColumn: the triage state (open, held or settled), so "which questions may triage answer" is one indexed read.
-- No CHECK constraints: a bad row stalls one event's savepoint, not the page, and the fold alone decides which state change is allowed. Schema version 48 (ViewSchema.Version):
-- an older views.db gains the table here and the projector rebuilds the views from the ledger, because the version differs. Numbered after 0020_board_bindings (no gaps, AW-DATA-005).
CREATE TABLE view_inbox_triage (
    key TEXT PRIMARY KEY,
    row_json TEXT NOT NULL,
    seq INTEGER NOT NULL,
    state TEXT GENERATED ALWAYS AS (json_extract(row_json, '$.state')) VIRTUAL
);
CREATE INDEX view_inbox_triage_state ON view_inbox_triage (state);
