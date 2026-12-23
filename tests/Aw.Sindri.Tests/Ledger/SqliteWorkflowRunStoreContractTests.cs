using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Ledger;

/// <summary>'workflow_run' and 'workflow_node_run' in ledger.db against the run store contract, on a fresh file.</summary>
[Lane(TestLane.Integration)]
public sealed class SqliteWorkflowRunStoreContractTests : WorkflowRunStoreContract, IDisposable
{
    private readonly TempHome _home = new();
    private readonly List<LedgerDatabase> _databases = [];

    public void Dispose()
    {
        foreach (var database in _databases)
        {
            database.Dispose();
        }

        _home.Dispose();
    }

    protected override IWorkflowRunStore Create(TimeProvider clock)
    {
        var database = new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), clock);
        _databases.Add(database);
        return new SqliteWorkflowRunStore(database, clock);
    }

    protected override async Task SetMaxRuns(IWorkflowRunStore store, WorkflowId workflow, int maxRuns)
    {
        await Sql($"INSERT INTO workflow (id, slug, name, active_revision, created_by) VALUES ('{workflow.Value}', 'contract-drift', 'Contract', 1, 'test')");
        await Sql(string.Create(CultureInfo.InvariantCulture,
            $"INSERT INTO workflow_revision (workflow_id, revision, spec, spec_hash, created_by, created_at) VALUES ('{workflow.Value}', 1, '{{\"maxRuns\":{maxRuns}}}', 'sha256:0', 'test', '2026-01-01T00:00:00Z')"));
    }

    // why: what the walk writes for a step that asks: its node row stays 'running' and the ledger holds the question under its key
    protected override async Task Ask(IWorkflowRunStore store, WorkflowRunId run)
    {
        _ = (await store.RecordNodeRun(new NodeRun(run, NodeId.From("ask"), 0, NodeRunStatus.Running, Input: null, Output: null, Truncated: false, Error: null, Usage: null), TestContext.Current.CancellationToken)).Value;
        await Row("workflow.question", run);
    }

    protected override Task Answer(IWorkflowRunStore store, WorkflowRunId run) => Row("workflow.answered", run);

    private Task Row(string type, WorkflowRunId run) =>
        Sql($"INSERT INTO events (id, type, schema_version, occurred_at, actor, tenant, ring, correlation_id, epoch, idempotency_key, payload_json) VALUES ('{type}:{run.Value}', '{type}', 1, '2026-01-01T00:00:00Z', 'test', 'local', 0, 'c', 1, '{type}:{run.Value}:ask', '{{}}')");

    // why: the workflow and ledger rows belong to other stores; the contract needs only the columns the run store reads
    private async Task Sql(string sql)
    {
        var written = await RecipeSessions.Write(_databases[^1], async ValueTask<Result<Unit>> (session, token) =>
        {
            var done = await RecipeSessions.Execute(session, new SqlStatement(sql), token);
            return done.IsError ? done.Error : Unit.Value;
        }, TestContext.Current.CancellationToken);
        _ = written.Value;
    }
}
