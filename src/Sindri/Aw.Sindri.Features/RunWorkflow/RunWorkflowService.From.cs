using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.RunWorkflow;

// Where a session's run comes from, and so which board card holds it.
internal sealed partial class RunWorkflowService
{
    // The graph run that launched the caller, else the card whose own agent it is. Both null for the owner, the Mate, a service and every other launch; a run of this same workflow is refused.
    private async ValueTask<Result<Origin>> From(WorkflowSlug slug, CancellationToken cancellationToken)
    {
        if (callers.Current is { IsMate: true } || callers.Current?.Launch is not { } launch)
        {
            return new Origin(Run: null, Card: null, Known: false);
        }

        var parent = await launches.RunOf(launch, cancellationToken).ConfigureAwait(false);
        if (parent.IsError)
        {
            return parent.Error;
        }

        if (parent.Value is { } run)
        {
            return WorkflowLoopRule.Decide(run, slug) is { } loop ? loop : new Origin(run, Card: null, Known: false);
        }

        return await OfCardsOwnAgent(launch, cancellationToken).ConfigureAwait(false);
    }

    // why: a card's own agent has no run; its launch says which card it counts for, and whether Sindri itself knows that card
    private async ValueTask<Result<Origin>> OfCardsOwnAgent(LaunchId launch, CancellationToken cancellationToken)
    {
        var card = await launches.CardOf(launch, cancellationToken).ConfigureAwait(false);
        var stamped = await launches.StampedCardOf(launch, cancellationToken).ConfigureAwait(false);
        if (card.IsError || stamped.IsError)
        {
            return card.IsError ? card.Error : stamped.Error;
        }

        return new Origin(Run: null, card.Value, Known: card.Value is not null && stamped.Value == card.Value);
    }

    private static Error? AnotherCard(JsonObject trigger, BoardCardId own) =>
        CardBoundRun.CardOf(trigger.ToJsonString()) is { } asked && asked != own
            ? SindriErrors.CardHandsOff.With($"This session belongs to the card {own.Value} and cannot start a run for another card ({asked.Value}).")
            : null;

    private static void Under(JsonObject trigger, WorkflowRun parent, LaunchId? asker)
    {
        CardBoundRun.Inherit(trigger, parent);
        if (CardBoundRun.CardOf(parent.Trigger) is not null)
        {
            AskedBy(trigger, asker);
        }

        trigger[CardBoundRun.LaunchRunField] = parent.Id.Value;
    }

    // why: only a session on the card is an asker whose seat the run works under
    private static void AskedBy(JsonObject trigger, LaunchId? asker)
    {
        if (asker is { } launch)
        {
            trigger[CardBoundRun.AskedByField] = launch.Value;
        }
    }

    private sealed record Origin(WorkflowRunId? Run, BoardCardId? Card, bool Known);
}
