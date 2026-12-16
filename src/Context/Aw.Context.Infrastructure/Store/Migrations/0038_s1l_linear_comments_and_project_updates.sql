-- Linear editing in Sindri (boards spec D5, 2026-12-15): a reply keeps the comment it answers, and a project update the owner posts is kept beside the project.
-- parent_id is null for a top-level comment and for every row written before this migration (the feed fills it on the next pass of an issue).
ALTER TABLE linear_comment ADD COLUMN parent_id TEXT NULL;

-- project_id is the Linear project id, health one of onTrack, atRisk, offTrack; created_at is the time Linear gave the update.
CREATE TABLE linear_project_update (
    id         TEXT PRIMARY KEY NOT NULL,
    project_id TEXT NOT NULL,
    health     TEXT NOT NULL,
    body       TEXT NOT NULL,
    author_id  TEXT NOT NULL,
    created_at TEXT NOT NULL
) STRICT;

CREATE INDEX linear_project_update_proj ON linear_project_update (project_id, created_at DESC);
