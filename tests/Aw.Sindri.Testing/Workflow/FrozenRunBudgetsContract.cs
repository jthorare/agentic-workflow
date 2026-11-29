using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Xunit;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>
/// The contract every <see cref="IFrozenRunBudgets"/> honours (#4550, #4601): the budget lives on the run's row, the first write wins, a run that started with no cap
/// reads 0, and a write for a run that has no row keeps nothing.
/// </summary>
public abstract class FrozenRunBudgetsContract
{
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("morning-check");

    /// <summary>The run the cases write to.</summary>
    protected static WorkflowRunId Run { get; } = WorkflowRunId.Of(_slug, 1, 1);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A fresh store with no runs.</summary>
    /// <returns>The store.</returns>
    protected abstract IFrozenRunBudgets Create();

    /// <summary>Records the row of <see cref="Run"/> where the store from <see cref="Create"/> looks for it.</summary>
    /// <returns>Done.</returns>
    protected abstract ValueTask Record();

    /// <summary>A run whose spec was never loaded has no budget recorded.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_run_that_never_froze_a_budget_reads_none_recorded()
    {
        var budgets = Create();
        await Record();

        Expect.Equal<long?>(expected: null, (await budgets.Frozen(Run, Token)).Value);
    }

    /// <summary>A retried load cannot move the budget the run started with.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_frozen_budget_reads_back_and_the_first_write_wins()
    {
        var budgets = Create();
        await Record();

        Expect.True((await budgets.Freeze(Run, 1000, Token)).IsSuccess);
        Expect.True((await budgets.Freeze(Run, 5000, Token)).IsSuccess);

        Expect.Equal<long?>(1000L, (await budgets.Frozen(Run, Token)).Value);
    }

    /// <summary>No cap is kept as 0, which is a recorded value: a later default does not replace it.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_run_that_started_with_no_cap_reads_zero_and_a_later_default_does_not_replace_it()
    {
        var budgets = Create();
        await Record();

        Expect.True((await budgets.Freeze(Run, tokens: null, Token)).IsSuccess);
        Expect.True((await budgets.Freeze(Run, 5000, Token)).IsSuccess);

        Expect.Equal<long?>(0L, (await budgets.Frozen(Run, Token)).Value);
    }

    /// <summary>A run with no row has no budget recorded.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_run_that_does_not_exist_reads_none_recorded() => Expect.Equal<long?>(expected: null, (await Create().Frozen(Run, Token)).Value);

    /// <summary>The budget is a column of the run's row: with no row the write succeeds and keeps nothing, also once the row appears.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_budget_frozen_for_a_run_with_no_row_is_not_kept()
    {
        var budgets = Create();

        Expect.True((await budgets.Freeze(Run, 1000, Token)).IsSuccess);
        Expect.Equal<long?>(expected: null, (await budgets.Frozen(Run, Token)).Value);

        await Record();
        Expect.Equal<long?>(expected: null, (await budgets.Frozen(Run, Token)).Value);
    }
}
