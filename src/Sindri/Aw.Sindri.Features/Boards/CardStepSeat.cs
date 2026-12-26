using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>A workflow step on a card waits for the card's own agent and then takes its place (docs/teams/linux/seams.md section 3), under the card's lock.</summary>
internal sealed class CardStepSeat(IWorkflowRunStore runs, ICardAutomationGate gate, IBoardCards cards, CardOwnAgents agents, CardOwnAgentStop stop) : ICardStepSeat
{
    public async ValueTask<Result<string?>> Claim(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken)
    {
        if (step.Value.Length > 0)
        {
            return Results.Success<string?>(value: null);   // stub: a step asks nobody yet
        }

        var read = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        if (!string.Equals(read.Value.Mode, WorkflowRunMode.Live, StringComparison.Ordinal) || CardBoundRun.CardOf(read.Value.Trigger) is not { } card)
        {
            return Results.Success<string?>(value: null);
        }

        var claimed = await gate.Owner(card, ct => Held(card, step, ct), cancellationToken).ConfigureAwait(false);
        if (claimed is { IsSuccess: true, Value: null })
        {
            stop.Over(step);
        }

        return claimed;
    }

    private async ValueTask<Result<string?>> Held(BoardCardId card, LaunchId step, CancellationToken cancellationToken)
    {
        var detail = await cards.Get(card, cancellationToken).ConfigureAwait(false);
        if (detail.IsError || detail.Value is not { } found)
        {
            return detail.IsError ? detail.Error : Results.Success<string?>(value: null);
        }

        var own = await agents.Of(found, cancellationToken).ConfigureAwait(false);
        if (own.IsError)
        {
            return own.Error;
        }

        foreach (var (launch, row) in own.Value)
        {
            var held = await stop.Waits((card, step), launch, row, cancellationToken).ConfigureAwait(false);
            if (held.IsError || held.Value is not null)
            {
                return held;
            }
        }

        return Results.Success<string?>(value: null);
    }
}
