-- Cross-workflow in-flight run reads (WorkflowRunSql.AllInFlight, used by CardRunsPort.Active on every hands-off write and
-- the 5-minute BoardHandsOffSweep) had no index without workflow_id, so SQLite scanned all of workflow_run and built a temp
-- B-tree for ORDER BY. This partial index serves 'status IN (queued, running, waiting) ORDER BY started_at, id'.
CREATE INDEX workflow_run_in_flight ON workflow_run (started_at, id) WHERE status IN ('queued', 'running', 'waiting');
