-- The boards, their cards, what each agent session works on and the worktrees Sindri tracks (boards spec, views.db 0018, D13, D14), the same base shape as the other
-- views (a key, the row as JSON text and the ledger sequence that last wrote it) plus virtual columns generated from the row's JSON, named after ViewColumn, so a read can
-- filter by them. No CHECK constraints: a bad row stalls one event's savepoint, not the page. A boolean column holds json_extract's 1 or 0 (the in-memory store reads a JSON
-- true or false the same way). The open-PR radar and the PR-only cards are not stored: they are composed at read time from Context's open PR records, so a 'views rebuild'
-- loses nothing. Schema version 43 (ViewSchema.Version): an older views.db gains the tables here and the projector rebuilds the views from the ledger, because the version
-- differs. Numbered after 0017_home_rows (no gaps, AW-DATA-005).
CREATE TABLE view_boards (
    key TEXT PRIMARY KEY,
    row_json TEXT NOT NULL,
    seq INTEGER NOT NULL
);
CREATE TABLE view_board_cards (
    key TEXT PRIMARY KEY,
    row_json TEXT NOT NULL,
    seq INTEGER NOT NULL,
    board TEXT GENERATED ALWAYS AS (json_extract(row_json, '$.board')) VIRTUAL,
    handsoff INTEGER GENERATED ALWAYS AS (json_extract(row_json, '$.handsOff')) VIRTUAL,
    primarypr TEXT GENERATED ALWAYS AS (json_extract(row_json, '$.primaryPr')) VIRTUAL,
    issuekey TEXT GENERATED ALWAYS AS (json_extract(row_json, '$.issueKey')) VIRTUAL
);
CREATE INDEX view_board_cards_board ON view_board_cards (board);
CREATE INDEX view_board_cards_ho ON view_board_cards (handsoff);
CREATE INDEX view_board_cards_pr ON view_board_cards (primarypr);
CREATE INDEX view_board_cards_issue ON view_board_cards (issuekey);
CREATE TABLE view_session_links (
    key TEXT PRIMARY KEY,
    row_json TEXT NOT NULL,
    seq INTEGER NOT NULL,
    projectid TEXT GENERATED ALWAYS AS (json_extract(row_json, '$.projectId')) VIRTUAL,
    issuekey TEXT GENERATED ALWAYS AS (json_extract(row_json, '$.issueKey')) VIRTUAL,
    primarypr TEXT GENERATED ALWAYS AS (json_extract(row_json, '$.primaryPr')) VIRTUAL
);
CREATE INDEX view_session_links_project ON view_session_links (projectid);
CREATE INDEX view_session_links_issue ON view_session_links (issuekey);
CREATE INDEX view_session_links_pr ON view_session_links (primarypr);
CREATE TABLE view_worktrees (
    key TEXT PRIMARY KEY,
    row_json TEXT NOT NULL,
    seq INTEGER NOT NULL,
    repo TEXT GENERATED ALWAYS AS (json_extract(row_json, '$.repo')) VIRTUAL,
    reclaimable INTEGER GENERATED ALWAYS AS (json_extract(row_json, '$.reclaimable')) VIRTUAL,
    primarypr TEXT GENERATED ALWAYS AS (json_extract(row_json, '$.primaryPr')) VIRTUAL
);
CREATE INDEX view_worktrees_repo ON view_worktrees (repo);
CREATE INDEX view_worktrees_reclaim ON view_worktrees (reclaimable);
CREATE INDEX view_worktrees_pr ON view_worktrees (primarypr);
