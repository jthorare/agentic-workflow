using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features;

/// <summary>The board card a re-run or a test run takes from the agent session that asks for it (boards spec REQ-9).</summary>
internal static class SessionRunCard
{
    /// <summary>
    /// The new run's trigger, bound to the card of the run that launched the asking session, or to the card whose own agent it is. A trigger that names another card is refused.
    /// The owner, the Mate and an unbound session keep the trigger as it is.
    /// </summary>
    internal static async ValueTask<Result<string>> Bound(JsonObject trigger, ICallerContextAccessor? callers, IGraphLaunchRuns? launches, IWorkflowRunStore runs, CancellationToken cancellationToken)
    {
        if (launches is null || callers?.Current is not { IsMate: false, Launch: { } launch })
        {
            return trigger.ToJsonString();
        }

        var launching = await launches.RunOf(launch, cancellationToken).ConfigureAwait(false);
        if (launching.IsError || launching.Value is not { } run)
        {
            return launching.IsError ? launching.Error : await OwnCard(trigger, launches, launch, cancellationToken).ConfigureAwait(false);
        }

        var parent = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        if (parent.IsError)
        {
            return parent.Error;
        }

        if (CardBoundRun.CardOf(parent.Value.Trigger) is { } own && Refusal(trigger, own) is { } refused)
        {
            return refused;
        }

        CardBoundRun.Inherit(trigger, parent.Value);
        return trigger.ToJsonString();
    }

    private static async ValueTask<Result<string>> OwnCard(JsonObject trigger, IGraphLaunchRuns launches, LaunchId launch, CancellationToken cancellationToken)
    {
        var card = await launches.CardOf(launch, cancellationToken).ConfigureAwait(false);
        if (card.IsError || card.Value is not { } own)
        {
            return card.IsError ? card.Error : trigger.ToJsonString();
        }

        if (Refusal(trigger, own) is { } refused)
        {
            return refused;
        }

        CardBoundRun.Bind(trigger, own);
        return trigger.ToJsonString();
    }

    private static Error? Refusal(JsonObject trigger, BoardCardId own) =>
        CardBoundRun.CardOf(trigger.ToJsonString()) is { } asked && asked != own
            ? SindriErrors.CardHandsOff.With($"This session belongs to the card {own.Value} and cannot start a run for another card ({asked.Value}).")
            : null;
}
