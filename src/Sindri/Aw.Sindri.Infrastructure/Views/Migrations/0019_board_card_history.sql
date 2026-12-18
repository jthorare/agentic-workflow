-- Each board card's history (issue 5247, views.db 0019): one row per 'board.card.*' event, keyed '<card>/<sequence:D19>', the same base shape as the other views (a key, the
-- row as JSON text and the ledger sequence that last wrote it) plus two virtual columns generated from the row's JSON, named after ViewColumn: the card a line belongs to,
-- and what a link names ('pr:owner/name#42', 'run:<id>'), so "which card holds this PR" is one indexed read. No CHECK constraints: a bad row stalls one event's savepoint,
-- not the page. The board-cards row (0018) gains its source, open link conflicts and last reopen inside its JSON, so its table does not change. Schema version 45
-- (ViewSchema.Version): an older views.db gains the table here and the projector rebuilds the views from the ledger, because the version differs. Numbered after
-- 0018_boards_worktrees_and_links (no gaps, AW-DATA-005).
CREATE TABLE view_board_card_history (
    key TEXT PRIMARY KEY,
    row_json TEXT NOT NULL,
    seq INTEGER NOT NULL,
    card TEXT GENERATED ALWAYS AS (json_extract(row_json, '$.card')) VIRTUAL,
    target TEXT GENERATED ALWAYS AS (json_extract(row_json, '$.target')) VIRTUAL
);
CREATE INDEX view_board_card_history_card ON view_board_card_history (card);
CREATE INDEX view_board_card_history_target ON view_board_card_history (target);
