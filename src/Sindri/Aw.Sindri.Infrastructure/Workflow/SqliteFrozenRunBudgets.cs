using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Ledger;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary>'workflow_run.token_budget' in ledger.db (#4550): the budget a run started with. A read of a file from before the column finds none recorded.</summary>
/// <param name="database">The ledger file.</param>
internal sealed class SqliteFrozenRunBudgets(LedgerDatabase database) : IFrozenRunBudgets
{
    public ValueTask<Result<Unit>> Freeze(WorkflowRunId run, long? tokens, CancellationToken cancellationToken) =>
        RecipeSessions.Write(database, async ValueTask<Result<Unit>> (session, token) =>
        {
            var written = await RecipeSessions.Execute(session, new SqlStatement(WorkflowRunSql.FreezeBudget, c => c.Bind("$id", run.Value).Bind("$tokens", tokens ?? 0L)), token).ConfigureAwait(false);
            return written.IsError ? written.Error : Unit.Value;
        }, cancellationToken);

    public async ValueTask<Result<long?>> Frozen(WorkflowRunId run, CancellationToken cancellationToken)
    {
        var read = await RecipeSessions.Read(database, LedgerDatabase.RunTokenBudgetVersion, [],
            (session, token) => RecipeSessions.List(session, new SqlStatement(WorkflowRunSql.FrozenBudget, c => c.Bind("$id", run.Value)), (IRowMapper<long>)CountMapper.Instance, token),
            cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        return read.Value.Count == 0 || read.Value[0] < 0 ? (long?)null : read.Value[0];
    }
}
