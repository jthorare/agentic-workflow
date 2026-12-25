-- Issue 6030: the queue of a card. A message for its agent is one row from the wake call until it is delivered, taken back
-- or released. Why not card_stage_turn: a turn there belongs to a stage session that already exists and to a card move
-- (stage_id, move_seq). A wake can come before any session and has neither.
CREATE TABLE card_wake (
    seq INTEGER PRIMARY KEY,
    card_id TEXT NOT NULL,
    request_id TEXT NOT NULL UNIQUE,
    event_key TEXT,
    request_hash TEXT NOT NULL,
    payload TEXT NOT NULL,
    source TEXT NOT NULL,
    state TEXT NOT NULL DEFAULT 'waiting'
        CHECK (state IN ('waiting','dispatched','uncertain','delivered','cancelled','released')),
    actor TEXT NOT NULL DEFAULT '',
    launch TEXT,
    tries INTEGER NOT NULL DEFAULT 0,
    recorded INTEGER NOT NULL DEFAULT 0,
    UNIQUE (card_id, event_key)
);

-- One message of a card is on its way at a time, and an uncertain one blocks the next until a person releases it.
CREATE UNIQUE INDEX card_wake_in_flight ON card_wake(card_id) WHERE state IN ('dispatched','uncertain');
CREATE INDEX card_wake_waiting ON card_wake(card_id, seq) WHERE state = 'waiting';
