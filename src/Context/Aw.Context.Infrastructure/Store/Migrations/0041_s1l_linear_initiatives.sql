-- The Linear filters' choices beyond a team's own lists (issue 5257): projects with their lead and teams, and initiatives, whose projects may span several teams.
-- Every row here is the last whole read of its part; a read that fails writes only linear_lookup_part.code.

-- state is the type of the project's status; lead_id is a Linear user id, null for a project nobody leads.
CREATE TABLE linear_project (
    id      TEXT PRIMARY KEY NOT NULL,
    name    TEXT NOT NULL,
    state   TEXT NOT NULL,
    lead_id TEXT NULL
) STRICT;

CREATE INDEX linear_project_lead ON linear_project (lead_id);

CREATE TABLE linear_project_team (
    project_id TEXT NOT NULL,
    team_id    TEXT NOT NULL,
    PRIMARY KEY (project_id, team_id)
) STRICT, WITHOUT ROWID;

-- parent_id may name an initiative Linear doesn't list (an archived one), and Linear's parents are not trusted to be free of cycles: a recursive read uses UNION, not UNION ALL.
CREATE TABLE linear_initiative (
    id        TEXT PRIMARY KEY NOT NULL,
    name      TEXT NOT NULL,
    status    TEXT NOT NULL,
    owner_id  TEXT NULL,
    parent_id TEXT NULL
) STRICT;

CREATE INDEX linear_initiative_parent ON linear_initiative (parent_id);

-- An initiative's own projects; a child initiative's projects are on the child's rows only.
CREATE TABLE linear_initiative_project (
    initiative_id TEXT NOT NULL,
    project_id    TEXT NOT NULL,
    PRIMARY KEY (initiative_id, project_id)
) STRICT, WITHOUT ROWID;

-- synced_at is the last whole read of the part, null when there was none; code is the error of a failed read since then, null after a good one.
CREATE TABLE linear_lookup_part (
    part      TEXT PRIMARY KEY NOT NULL CHECK (part IN ('teams', 'projects', 'initiatives')),
    synced_at TEXT NULL,
    code      TEXT NULL
) STRICT;
