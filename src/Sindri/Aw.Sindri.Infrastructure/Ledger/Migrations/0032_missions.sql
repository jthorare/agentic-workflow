-- A mission: a goal, a frozen stage list per revision and one card per stage. Waves are derived, never stored.
CREATE TABLE missions (
    mission_id TEXT PRIMARY KEY,
    repo TEXT NOT NULL,
    goal TEXT NOT NULL,
    cap INTEGER NOT NULL CHECK (cap > 0),
    state TEXT NOT NULL,
    current_revision INTEGER NOT NULL CHECK (current_revision > 0),
    decisions_json TEXT
);

CREATE TABLE mission_revisions (
    mission_id TEXT NOT NULL REFERENCES missions (mission_id),
    revision INTEGER NOT NULL CHECK (revision > 0),
    tasks_json TEXT NOT NULL,
    hash TEXT NOT NULL,
    fix_stage TEXT,
    PRIMARY KEY (mission_id, revision)
);

CREATE TABLE mission_cards (
    mission_id TEXT NOT NULL REFERENCES missions (mission_id),
    revision INTEGER NOT NULL,
    stage_id TEXT NOT NULL,
    attempt INTEGER NOT NULL CHECK (attempt > 0),
    state TEXT NOT NULL,
    merge TEXT NOT NULL DEFAULT 'me' CHECK (merge IN ('me','auto')),
    merge_set_by TEXT,
    merge_suggest TEXT NOT NULL DEFAULT 'me' CHECK (merge_suggest IN ('me','auto')),
    card_text TEXT NOT NULL DEFAULT '',
    UNIQUE (mission_id, stage_id, attempt)
);

-- Append-only: every launch that worked on a card. No revision resets it.
CREATE TABLE mission_card_sessions (
    seq INTEGER PRIMARY KEY,
    mission_id TEXT NOT NULL REFERENCES missions (mission_id),
    stage_id TEXT NOT NULL,
    launch_id TEXT NOT NULL,
    parent_launch_id TEXT
);

CREATE TABLE mission_entries (
    seq INTEGER PRIMARY KEY,
    mission_id TEXT NOT NULL REFERENCES missions (mission_id),
    kind TEXT NOT NULL,
    stage_id TEXT,
    payload_json TEXT NOT NULL,
    by TEXT NOT NULL
);
