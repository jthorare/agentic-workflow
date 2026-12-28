-- Issue 6030: when a message was kept, for the seat's list of waiting messages (docs/teams/linux/seams.md section 2).
-- A row from before this column has no time.
ALTER TABLE card_wake ADD COLUMN at TEXT;
