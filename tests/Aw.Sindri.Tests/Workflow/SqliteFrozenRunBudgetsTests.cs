using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>'workflow_run.token_budget' in ledger.db (migration 25, #4550) against the kept-budget contract the fake honours too, on a fresh file.</summary>
[Lane(TestLane.Integration)]
public sealed class SqliteFrozenRunBudgetsTests : FrozenRunBudgetsContract, IDisposable
{
    private readonly TempHome _home = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly LedgerDatabase _database;
    private readonly SqliteFrozenRunBudgets _budgets;

    public SqliteFrozenRunBudgetsTests()
    {
        _database = new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), _clock);
        _budgets = new SqliteFrozenRunBudgets(_database);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _database.Dispose();
        _home.Dispose();
    }

    protected override IFrozenRunBudgets Create() => _budgets;

    protected override async ValueTask Record()
    {
        var runs = new SqliteWorkflowRunStore(_database, _clock);
        _ = (await runs.Insert(new WorkflowRun(Run, WorkflowId.From("WF-00000000000000000000000000000001"), 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, _clock.GetUtcNow(), EndedAt: null), Token)).Value;
    }

    [Fact]
    public void The_migration_that_adds_the_column_is_numbered_25() =>
        Assert.Contains(LedgerDatabase.Migrations, static m => m.Version == LedgerDatabase.RunTokenBudgetVersion && m.Name.Contains("token_budget", StringComparison.Ordinal));
}
