using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

[AwService(AwServiceLifetime.Singleton, typeof(IColumnRuleState))]
internal sealed class ColumnRuleState(IBoardViewReader views, IBoardLedger ledger, HeldLease held, EventFactory events) : IColumnRuleState
{
    public async ValueTask<Result<bool>> Refuse(WorkflowRun run, CancellationToken cancellationToken)
    {
        if (BoardRunOrigin.Card(run.Trigger) is not { } card || BoardRunOrigin.EnteredColumn(run.Trigger) is not { } column
            || BoardRunOrigin.Of(run.Trigger)?["bindingId"]?.ToString() is not { } rule)
        {
            return false;
        }

        var row = await views.Get<BoardBindingRow>(ViewNames.BoardBindings, rule, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        if (StillWants(row.Value, run.Id))
        {
            return false;
        }

        // why: the run's own key, so the later look at its end finds the card already told
        var said = new BoardBindingSettled(card, Moved: false, BoardAutoMoveReasons.RuleStopped, column, run.Id, BoardBindingId.From(rule));
        return await Say(said, run.Id, cancellationToken).ConfigureAwait(false);
    }

    // why: a run's id starts with its workflow's slug, so a rule that now starts another workflow shows here
    private static bool StillWants(BoardBindingRow? rule, WorkflowRunId run) =>
        rule is { Paused: false, Disabled: false, Workflow: { } workflow } && run.Value.StartsWith(workflow.Value + "@", StringComparison.Ordinal);

    private async ValueTask<Result<bool>> Say(BoardBindingSettled said, WorkflowRunId run, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var appended = await ledger.Append(events.Entry(EventTypes.BoardBindingSettled, said, BoardRunOutcomeRules.Key(run)), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : true;
    }
}
