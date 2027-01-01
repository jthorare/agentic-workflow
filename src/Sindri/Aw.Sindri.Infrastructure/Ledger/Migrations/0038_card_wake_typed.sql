-- Issue 7124: when a message was typed into the agent's terminal, right before the first key. The agent's conversation proves it only
-- with a line from then on, also after a restart. A row that was never typed, or was typed before this column, has no time.
ALTER TABLE card_wake ADD COLUMN typed TEXT;
