-- Memory provenance (boards spec PR 11d): where a fact's text came from and how far it is trusted. All columns are optional,
-- so a fact written before this migration reads back with nulls (trust: agent-written). scope + content_hash is the exact-duplicate key.
ALTER TABLE memory_fact ADD COLUMN scope TEXT;
ALTER TABLE memory_fact ADD COLUMN trust_level TEXT CHECK (trust_level IS NULL OR trust_level IN ('AgentWritten', 'Imported', 'OwnerAuthored'));
ALTER TABLE memory_fact ADD COLUMN provider TEXT;
ALTER TABLE memory_fact ADD COLUMN source_path TEXT;
ALTER TABLE memory_fact ADD COLUMN content_hash TEXT;
CREATE INDEX memory_fact_by_scope_hash ON memory_fact (memory_id, scope, content_hash);
