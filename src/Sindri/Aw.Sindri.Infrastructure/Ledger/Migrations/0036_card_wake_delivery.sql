-- Issue 6030: what delivering a card message needs to record: who asked, which launch it was typed into, how many times it was
-- tried and whether the card's history has it.
ALTER TABLE card_wake ADD COLUMN actor TEXT NOT NULL DEFAULT '';
ALTER TABLE card_wake ADD COLUMN launch TEXT;
ALTER TABLE card_wake ADD COLUMN tries INTEGER NOT NULL DEFAULT 0;
ALTER TABLE card_wake ADD COLUMN recorded INTEGER NOT NULL DEFAULT 0;
