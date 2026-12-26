namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary>The run store's SQL (ledger.db, migration 0009_workflow_runs).</summary>
internal static class WorkflowRunSql
{
    /// <summary>A run row (columns in <see cref="WorkflowRunMapper"/> order).</summary>
    internal const string SelectRun = "SELECT id, workflow_id, revision, trigger, status, outputs, error, item_id, started_at, ended_at, mode, test_options, seen_at FROM workflow_run";

    internal const string ById = SelectRun + " WHERE id = $id";

    internal const string InFlight = SelectRun + " WHERE workflow_id = $workflow AND status IN ('queued', 'running', 'waiting') ORDER BY started_at, id";

    internal const string AllInFlight = SelectRun + " WHERE status IN ('queued', 'running', 'waiting') ORDER BY started_at, id";

    // why: the admit path counts live runs only, so a test run never takes a one-per-workflow slot or queues a live run (spec §3.2); InFlight keeps both for purge.
    internal const string LiveInFlight = SelectRun + " WHERE workflow_id = $workflow AND mode = 'live' AND status IN ('queued', 'running', 'waiting') ORDER BY started_at, id";

    // why: the recent list is live runs only, filtered in the query so a test row takes no room in a page (spec §3.2: LatestSucceeded and the repair pass read pages of it)
    internal const string Recent = SelectRun + " WHERE workflow_id = $workflow AND mode = 'live' ORDER BY started_at DESC, CAST(substr(id, instr(id, ':') + 1) AS INTEGER) DESC LIMIT $limit OFFSET $offset";

    // why: a delete says how many runs it keeps, so this counts every row of the workflow, test runs included (spec 2026-11-12 §4.9)
    internal const string CountAll = "SELECT COUNT(*) FROM workflow_run WHERE workflow_id = $workflow";
    internal const string Occurrence = "CAST(substr(id, instr(id, ':') + 1) AS INTEGER)";

    // why: the filtered runs read (#4334): every filter is in the query, a null parameter turns its filter off, so a filter reaches past the page cap; 'before' keeps the runs after that run in this order
    internal const string Find = SelectRun + " WHERE workflow_id = $workflow AND mode = 'live'"
        + " AND ($statuses IS NULL OR instr($statuses, ',' || status || ',') > 0)"
        + " AND ($since IS NULL OR started_at >= $since) AND ($until IS NULL OR started_at < $until)"
        + " AND ($beforeAt IS NULL OR started_at < $beforeAt OR (started_at = $beforeAt AND " + Occurrence + " < $beforeOccurrence))"
        + " ORDER BY started_at DESC, " + Occurrence + " DESC LIMIT $limit OFFSET $offset";

    internal const string Running = SelectRun + " WHERE status = 'running' ORDER BY started_at, id";
    internal const string QueuedWorkflows = "SELECT DISTINCT workflow_id FROM workflow_run WHERE status = 'queued' ORDER BY workflow_id";

    // why: the next test number reads test rows only, in the person-and-agent band, so a live run never moves it and a test never takes a live number (spec 2026-11-12 §3.2); one row always comes back
    internal const string NextTest = "SELECT COALESCE(MAX(" + Occurrence + "), $first - 1) + 1 FROM workflow_run WHERE workflow_id = $workflow AND revision = $revision AND mode = 'test' AND " + Occurrence + " BETWEEN $first AND $last";

    // why: "tested" reads the newest ended test of one revision (spec 2026-11-12 §3.2); a running test is skipped, so it neither passes nor clears; the filter is in the query, so live rows never take its one row
    internal const string LatestEndedTest = SelectRun + " WHERE workflow_id = $workflow AND revision = $revision AND mode = 'test' AND status IN ('succeeded', 'failed', 'cancelled') ORDER BY started_at DESC, " + Occurrence + " DESC LIMIT 1";

    internal const string LatestOfKind = SelectRun + " WHERE workflow_id = $workflow AND json_extract(trigger, '$.kind') = $kind AND mode = 'live' ORDER BY CAST(substr(id, instr(id, ':') + 1) AS INTEGER) DESC LIMIT 1";

    internal const string InsertRun =
        "INSERT INTO workflow_run (id, workflow_id, revision, trigger, status, outputs, error, item_id, started_at, mode, test_options) VALUES ($id, $workflow, $revision, $trigger, $status, $outputs, $error, $item, $at, $mode, $options)";

    // why: live failed runs the owner has not opened, across every workflow; the filter is in the query, so a test row or a seen run takes no room (Home spec §3.3, E1)
    internal const string FailedUnseen = SelectRun + " WHERE status = 'failed' AND seen_at IS NULL AND mode = 'live' ORDER BY started_at DESC, id DESC LIMIT $limit";

    // workflow_call (issue 6774): no index, since a box holds thousands of runs at most and a call is rare; a re-run copies the source trigger's fields, so only the hand start counts
    internal const string SelectByRequest = SelectRun + " WHERE mode = 'live' AND json_extract(trigger, '$.call.requestId') = $request AND json_extract(trigger, '$.kind') = 'manual' LIMIT 1";

    internal const string MarkSeen = "UPDATE workflow_run SET seen_at = $at WHERE id = $id AND seen_at IS NULL AND status = 'failed'";

    // why: the budget a run started with (#4550): the first write wins, and -1 on a read is "none recorded" (a NULL, or no such run), 0 is "started with no cap"
    internal const string FreezeBudget = "UPDATE workflow_run SET token_budget = $tokens WHERE id = $id AND token_budget IS NULL";

    internal const string FrozenBudget = "SELECT COALESCE(token_budget, -1) FROM workflow_run WHERE id = $id";

    internal const string SetItem = "UPDATE workflow_run SET item_id = $item WHERE id = $id AND item_id IS NULL";

    internal const string SetEnded = "UPDATE workflow_run SET ended_at = $at WHERE id = $id";

    private const string Update = "UPDATE workflow_run SET status = $status, outputs = COALESCE($outputs, outputs), error = $error, ended_at = $ended WHERE id = $id";

    // why: every change is conditional, so a run that already ended never moves again, whatever order two writers arrive in; the caller reads the row back to see whether its change applied.

    /// <summary>Any move of a run that has not ended.</summary>
    internal const string SetStatus = Update + " AND status NOT IN ('succeeded', 'failed', 'cancelled')";

    /// <summary>Putting a run back to queued: only a running one (a launch that never reached Temporal).</summary>
    internal const string Requeue = Update + " AND status = 'running'";

    /// <summary>Starting a queued run (promote) and cancelling one (a queued cancel): only a run that is still queued.</summary>
    internal const string FromQueued = Update + " AND status = 'queued'";

    /// <summary>Removing a run that never reached Temporal.</summary>
    internal const string Discard = "DELETE FROM workflow_run WHERE id = $id AND status = 'running'";

    // why: the limit is the live revision's, so activating a new number reaches runs already queued; a workflow with no active revision reads the run's own
    internal const string MaxRuns = "SELECT json_extract(r.spec, '$.maxRuns') FROM workflow w JOIN workflow_revision r ON r.workflow_id = w.id AND r.revision = COALESCE(w.active_revision, $revision) WHERE w.id = $workflow";

    /// <summary>
    /// How many live runs of a workflow are stopped on a person: every step the run has going has a newest question ('workflow.question:&lt;run&gt;:&lt;node&gt;[:&lt;item&gt;][:qN]') with no
    /// 'workflow.answered' under the same key, asked by the step's current agent session when a session asked (the newest 'workflow.node.agent.changed' of the step names it).
    /// </summary>
    // why: '+seq' keeps SQLite on the key index; a bare MAX(seq) or ORDER BY seq walks the whole events table backwards
    internal const string Asking =
        "WITH step (run, asked, agent) AS (SELECT n.run_id, " +
        "'workflow.question:' || n.run_id || ':' || n.node_id || CASE WHEN n.item_index > 0 THEN ':' || n.item_index ELSE '' END, " +
        "'workflow.node.agent.changed:' || n.run_id || ':' || n.node_id || ':' || n.item_index " +
        "FROM workflow_run r JOIN workflow_node_run n ON n.run_id = r.id WHERE r.workflow_id = $workflow AND r.mode = 'live' AND r.status IN ('running', 'waiting') AND n.status IN ('running', 'waiting')), " +
        "going (run, stopped) AS (SELECT s.run, EXISTS (SELECT 1 FROM events q " +
        "WHERE q.seq = (SELECT MAX(+k.seq) FROM events k WHERE k.idempotency_key = s.asked OR (k.idempotency_key >= s.asked || ':q' AND k.idempotency_key < s.asked || ':r')) " +
        "AND NOT EXISTS (SELECT 1 FROM events a WHERE a.idempotency_key = 'workflow.answered' || substr(q.idempotency_key, length('workflow.question') + 1)) " +
        "AND COALESCE(json_extract(q.payload_json, '$.launch'), '') IN ('', COALESCE(" +
        "(SELECT json_extract(c.payload_json, '$.launchId') FROM events c WHERE c.idempotency_key >= s.agent || ':' AND c.idempotency_key < s.agent || ';' ORDER BY +c.seq DESC LIMIT 1), " +
        "json_extract(q.payload_json, '$.launch')))) FROM step s) " +
        "SELECT COUNT(*) FROM (SELECT run FROM going GROUP BY run HAVING MIN(stopped) = 1)";

    internal const string UpsertTick =
        "INSERT INTO workflow_schedule_tick (workflow_id, last_tick) VALUES ($workflow, $tick) ON CONFLICT (workflow_id) DO UPDATE SET last_tick = excluded.last_tick WHERE excluded.last_tick > workflow_schedule_tick.last_tick";

    internal const string SelectTick = "SELECT last_tick FROM workflow_schedule_tick WHERE workflow_id = $workflow";

    internal const string UpsertNodeRun =
        "INSERT INTO workflow_node_run (run_id, node_id, item_index, status, input, output, truncated, error, usage, raw, started_at, ended_at) VALUES ($run, $node, $item, $status, $input, $output, $truncated, $error, $usage, $raw, $started, $ended) " +
        "ON CONFLICT (run_id, node_id, item_index) DO UPDATE SET status = excluded.status, input = excluded.input, output = excluded.output, truncated = excluded.truncated, error = excluded.error, usage = excluded.usage, raw = excluded.raw, started_at = COALESCE(workflow_node_run.started_at, excluded.started_at), ended_at = excluded.ended_at";

    internal const string SelectNodeRuns =
        "SELECT run_id, node_id, item_index, status, input, output, truncated, error, usage, raw, started_at, ended_at FROM workflow_node_run WHERE run_id = $run ORDER BY node_id, item_index";

    internal const string SelectNodeRunsOf =
        "SELECT run_id, node_id, item_index, status, input, output, truncated, error, usage, raw, started_at, ended_at FROM workflow_node_run WHERE run_id IN (SELECT value FROM json_each($runs)) ORDER BY run_id, node_id, item_index";

    internal const string SelectNodeRunsForItem =
        "SELECT run_id, node_id, item_index, status, input, output, truncated, error, usage, raw, started_at, ended_at FROM workflow_node_run WHERE run_id = $run AND (item_index = 0 OR item_index = $item) ORDER BY node_id, item_index";
}
