-- Issue 6030: a card has one seat, whatever stage holds it.
-- A file that already has two active rows for one card: nothing proves that either agent is gone, so all of them stop at
-- 'paused', and a person looks. A later proven exit still ends a row. A 'starting' row that never started stays 'paused':
-- its launch.failed only ends a 'starting' row (the card_stage_launch_event trigger of 0030).
UPDATE card_stage_session
SET state = 'paused', reason = 'two agents for one card before the one-seat rule'
WHERE state IN ('starting','live','stopping')
    AND card_id IN (SELECT card_id FROM card_stage_session WHERE state IN ('starting','live','stopping')
                    GROUP BY card_id HAVING count(*) > 1);

CREATE UNIQUE INDEX card_stage_seat ON card_stage_session(card_id) WHERE state IN ('starting','live','stopping');

-- One event wakes one agent, also when two workflows see it and across a restart.
ALTER TABLE card_stage_turn ADD COLUMN event_key TEXT;
CREATE UNIQUE INDEX card_turn_event ON card_stage_turn(card_id, event_key) WHERE event_key IS NOT NULL;
