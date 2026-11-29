using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>'workflow_run.token_budget' in ledger.db (migration 25, #4550): the budget a run started with, written once.</summary>
[Lane(TestLane.Integration)]
public sealed class SqliteFrozenRunBudgetsTests : IDisposable
{
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("morning-check");
    private static readonly WorkflowRunId _run = WorkflowRunId.Of(_slug, 1, 1);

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

    private async Task Record()
    {
        var runs = new SqliteWorkflowRunStore(_database, _clock);
        _ = (await runs.Insert(new WorkflowRun(_run, WorkflowId.From("WF-00000000000000000000000000000001"), 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, _clock.GetUtcNow(), EndedAt: null), Token)).Value;
    }

    [Fact]
    public void The_migration_that_adds_the_column_is_numbered_25() =>
        Assert.Contains(LedgerDatabase.Migrations, static m => m.Version == LedgerDatabase.RunTokenBudgetVersion && m.Name.Contains("token_budget", StringComparison.Ordinal));

    [Fact]
    public async Task A_run_that_never_froze_a_budget_reads_none_recorded()
    {
        await Record();

        Assert.Null((await _budgets.Frozen(_run, Token)).Value);
    }

    [Fact]
    public async Task A_frozen_budget_reads_back_and_the_first_write_wins()
    {
        await Record();

        Assert.True((await _budgets.Freeze(_run, 1000, Token)).IsSuccess);
        Assert.True((await _budgets.Freeze(_run, 5000, Token)).IsSuccess);

        Assert.Equal(1000L, (await _budgets.Frozen(_run, Token)).Value);
    }

    [Fact]
    public async Task A_run_that_started_with_no_cap_reads_zero_and_a_later_default_does_not_replace_it()
    {
        await Record();

        Assert.True((await _budgets.Freeze(_run, tokens: null, Token)).IsSuccess);
        Assert.True((await _budgets.Freeze(_run, 5000, Token)).IsSuccess);

        Assert.Equal(0L, (await _budgets.Frozen(_run, Token)).Value);
    }

    [Fact]
    public async Task A_run_that_does_not_exist_reads_none_recorded() => Assert.Null((await _budgets.Frozen(_run, Token)).Value);
}
