-- Column-to-workflow bindings on boards (issue 5248, views.db 0020): one row per binding, keyed by binding id ('bnd_...'),
-- with a virtual 'board' column so reads can filter bindings per board. Schema version 47 (ViewSchema.Version).
-- Numbered after 0019_board_card_history (no gaps, AW-DATA-005).
CREATE TABLE view_board_bindings (
    key TEXT PRIMARY KEY,
    row_json TEXT NOT NULL,
    seq INTEGER NOT NULL,
    board TEXT GENERATED ALWAYS AS (json_extract(row_json, '$.board')) VIRTUAL
);
CREATE INDEX view_board_bindings_board ON view_board_bindings (board);
