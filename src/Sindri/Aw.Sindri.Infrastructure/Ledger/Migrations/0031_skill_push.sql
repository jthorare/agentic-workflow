CREATE TABLE skill_push (
    workflow_id TEXT NOT NULL,
    revision INTEGER NOT NULL,
    node TEXT NOT NULL,
    repo TEXT NOT NULL,
    spec_hash TEXT NOT NULL,
    folder_sha TEXT NOT NULL,
    PRIMARY KEY (workflow_id, revision, node),
    FOREIGN KEY (workflow_id, revision) REFERENCES workflow_revision(workflow_id, revision)
);
