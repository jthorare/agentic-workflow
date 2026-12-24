CREATE TABLE reply_reservations (
  target TEXT NOT NULL PRIMARY KEY,
  card TEXT NOT NULL,
  reply_id TEXT NOT NULL,
  request_seq INTEGER NOT NULL UNIQUE REFERENCES events(seq),
  UNIQUE(card, reply_id)
);

-- Seek the latest edit of each kind independently. Ignore unrelated payloads.
CREATE INDEX events_reply_card_state ON events(type, json_extract(payload_json, '$.card'), seq)
WHERE type GLOB 'board.card.*' AND json_valid(payload_json);

-- Automated reopens use a revert key instead of a version key. Match the fold's maximum version.
CREATE INDEX events_reply_card_version ON events(json_extract(payload_json, '$.card'), json_extract(payload_json, '$.version') DESC)
WHERE type IN ('board.card.updated','board.card.moved','board.card.pr.bound','board.card.flags.set','board.card.reopened')
  AND json_valid(payload_json);
