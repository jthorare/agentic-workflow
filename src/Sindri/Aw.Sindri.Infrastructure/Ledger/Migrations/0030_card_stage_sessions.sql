-- Reconcile the pre-0029 launches before the first provider start. Board projections are disposable.
CREATE TABLE card_stage_session (
    card_id TEXT NOT NULL,
    stage_id TEXT NOT NULL,
    generation INTEGER NOT NULL DEFAULT 1 CHECK (generation > 0),
    state TEXT NOT NULL DEFAULT 'reconciling'
        CHECK (state IN ('reconciling','starting','live','stopping','ended','paused')),
    launch_id TEXT UNIQUE,
    provider TEXT,
    provider_session TEXT,
    worktree TEXT,
    grants_hash TEXT,
    reason TEXT,
    PRIMARY KEY (card_id, stage_id)
);

CREATE TABLE card_stage_turn (
    seq INTEGER PRIMARY KEY,
    card_id TEXT NOT NULL,
    stage_id TEXT NOT NULL,
    message_id TEXT NOT NULL,
    move_seq INTEGER NOT NULL CHECK (move_seq > 0),
    run_id TEXT,
    node_id TEXT,
    item_index INTEGER,
    attempt INTEGER,
    payload TEXT NOT NULL,
    generation INTEGER CHECK (generation > 0),
    state TEXT NOT NULL DEFAULT 'pending'
        CHECK (state IN ('pending','dispatched','confirmed','uncertain')),
    outcome TEXT CHECK (outcome IN ('completed','cancelled','refused','failed')),
    CHECK (state = 'pending' OR generation IS NOT NULL),
    CHECK (outcome IS NULL OR state IN ('pending','confirmed')),
    CHECK ((node_id IS NULL AND item_index IS NULL AND attempt IS NULL)
        OR (run_id IS NOT NULL AND node_id IS NOT NULL AND item_index IS NOT NULL AND attempt IS NOT NULL)),
    FOREIGN KEY (card_id, stage_id) REFERENCES card_stage_session (card_id, stage_id),
    UNIQUE (card_id, stage_id, message_id),
    UNIQUE (run_id, node_id, item_index, attempt)
);

-- An uncertain delivery holds the lease until reconciled, even across generations.
CREATE UNIQUE INDEX card_stage_lease ON card_stage_turn(card_id, stage_id)
    WHERE state IN ('dispatched','uncertain');
CREATE INDEX card_stage_outstanding ON card_stage_turn(card_id, stage_id, seq)
    WHERE state <> 'confirmed' AND outcome IS NULL;

-- The caller checks message identity before inserting. Count encoded bytes, including non-ASCII text.
CREATE TRIGGER card_stage_limit BEFORE INSERT ON card_stage_turn
WHEN NEW.state <> 'confirmed' AND NEW.outcome IS NULL
BEGIN
    SELECT RAISE(ABORT, 'card stage queue full')
    FROM (SELECT count(*) AS turns, coalesce(sum(length(CAST(payload AS BLOB))),0) AS bytes
          FROM card_stage_turn
          WHERE card_id = NEW.card_id AND stage_id = NEW.stage_id
            AND state <> 'confirmed' AND outcome IS NULL)
    WHERE turns >= 32 OR bytes + length(CAST(NEW.payload AS BLOB)) > 1048576;
END;

-- Tie callbacks to the unique launch still owning this generation. A lost heartbeat proves no exit.
CREATE TRIGGER card_stage_launch_event AFTER INSERT ON events
WHEN NEW.type IN ('launch.started','launch.session-reported','launch.failed','session.ended')
    AND json_valid(NEW.payload_json)
BEGIN
    UPDATE card_stage_session
    SET state = CASE
            WHEN NEW.type = 'session.ended' AND json_extract(NEW.payload_json,'$.reason') IN ('exit','limit') THEN 'ended'
            WHEN NEW.type = 'session.ended' THEN 'paused'
            WHEN NEW.type = 'launch.failed' AND state = 'starting' THEN 'ended'
            WHEN NEW.type = 'launch.started' AND state = 'starting' THEN 'live'
            ELSE state END,
        provider_session = CASE WHEN NEW.type IN ('launch.started','launch.session-reported')
            THEN coalesce(json_extract(NEW.payload_json,'$.sessionId'), provider_session)
            ELSE provider_session END
    WHERE launch_id = json_extract(NEW.payload_json,'$.launchId');
END;
