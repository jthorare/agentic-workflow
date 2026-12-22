CREATE TABLE view_board_card_replies (
    key TEXT PRIMARY KEY,
    row_json TEXT NOT NULL,
    seq INTEGER NOT NULL,
    card TEXT GENERATED ALWAYS AS (json_extract(row_json, '$.card')) VIRTUAL
);
CREATE INDEX view_board_card_replies_card_seq ON view_board_card_replies (card, seq);
