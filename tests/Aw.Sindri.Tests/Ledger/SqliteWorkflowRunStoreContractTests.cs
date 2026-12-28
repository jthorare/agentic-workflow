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
    private readonly Dictionary<RunStep, int> _rounds = [];
    private int _sessions;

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

    [Fact]
    public async Task Waiting_runs_keep_their_order_over_a_restart()
    {
        var workflow = WorkflowId.From("WF-00000000000000000000000000000009");
        var slug = WorkflowSlug.From("restart-order");
        var at = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var stop = TestContext.Current.CancellationToken;
        var before = Create(TimeProvider.System);
        foreach (var (occurrence, status) in new[] { (1, WorkflowRunStatus.Running), (2, WorkflowRunStatus.Queued), (3, WorkflowRunStatus.Queued) })
        {
            var run = new WorkflowRun(WorkflowRunId.Of(slug, 1, occurrence), workflow, 1, """{"kind":"manual"}""", status, Outputs: null, Error: null, ItemId: null, at.AddMinutes(occurrence), EndedAt: null);
            _ = (await before.Insert(run, stop)).Value;
        }

        var after = Create(TimeProvider.System);
        foreach (var (ends, next) in new[] { (1, 2), (2, 3) })
        {
            _ = (await after.SetStatus(WorkflowRunId.Of(slug, 1, ends), WorkflowRunStatus.Succeeded, outputs: null, error: null, stop)).Value;
            Assert.Equal(WorkflowRunId.Of(slug, 1, next), (await after.PromoteOldestQueued(workflow, stop)).Value!.Id);
        }
    }

    protected override async Task SetMaxRuns(IWorkflowRunStore store, WorkflowId workflow, int maxRuns)
    {
        await Sql($"INSERT INTO workflow (id, slug, name, active_revision, created_by) VALUES ('{workflow.Value}', 'contract-drift', 'Contract', 1, 'test')");
        await Sql(string.Create(CultureInfo.InvariantCulture,
            $"INSERT INTO workflow_revision (workflow_id, revision, spec, spec_hash, created_by, created_at) VALUES ('{workflow.Value}', 1, '{{\"maxRuns\":{maxRuns}}}', 'sha256:0', 'test', '2026-01-01T00:00:00Z')"));
    }

    // why: what the walk and the question port write, under their ledger keys: a step's later questions end in ':q2' and on
    protected override Task Ask(IWorkflowRunStore store, RunStep step, string? launch)
    {
        _rounds[step] = _rounds.GetValueOrDefault(step) + 1;
        return Row("workflow.question", Question(step), launch is null ? "{}" : "{\"launch\":\"" + launch + "\"}");
    }

    protected override Task Answer(IWorkflowRunStore store, RunStep step) => Row("workflow.answered", Question(step), "{}");

    protected override Task Session(IWorkflowRunStore store, RunStep step, string launch)
    {
        _sessions++;
        var key = string.Create(CultureInfo.InvariantCulture, $"{step.Run.Value}:{step.Node.Value}:{step.Item}:{_sessions}");
        return Row("workflow.node.agent.changed", key, "{\"launchId\":\"" + launch + "\"}");
    }

    // The key after the event type: the step, and the round of its newest question.
    private string Question(RunStep step)
    {
        var item = step.Item > 0 ? string.Create(CultureInfo.InvariantCulture, $":{step.Item}") : string.Empty;
        var round = _rounds[step] > 1 ? string.Create(CultureInfo.InvariantCulture, $":q{_rounds[step]}") : string.Empty;
        return $"{step.Run.Value}:{step.Node.Value}{item}{round}";
    }

    private Task Row(string type, string key, string payload) =>
        Sql($"INSERT INTO events (id, type, schema_version, occurred_at, actor, tenant, ring, correlation_id, epoch, idempotency_key, payload_json) VALUES ('{type}:{key}', '{type}', 1, '2026-01-01T00:00:00Z', 'test', 'local', 0, 'c', 1, '{type}:{key}', '{payload}')");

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
