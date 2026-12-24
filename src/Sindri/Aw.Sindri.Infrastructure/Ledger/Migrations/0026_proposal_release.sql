-- Proposal release (issue 3787): the owner puts a parked (held) proposal back in the queue. 'released_by' is the caller's actor ('human:cli')
-- and 'released_at' the time, both of the last release; null when the proposal was never released. Ledger migration 26.
ALTER TABLE proposal ADD COLUMN released_by TEXT;
ALTER TABLE proposal ADD COLUMN released_at TEXT;
