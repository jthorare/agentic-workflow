-- Issue 7063: why Sindri gave a card's message up. NULL for a message that a person took back, and for every row from before this column.
ALTER TABLE card_wake ADD COLUMN dropped TEXT;
