using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.CardTies;

/// <summary>The board card a re-run or a test run takes from the agent session that asks for it (boards spec REQ-9).</summary>
public static class SessionRunCard
{
    /// <summary>
    /// The new run's trigger, bound to the card of the run that launched the asking session, or to the card whose own agent it is. A trigger that names another card is refused.
    /// The owner, the Mate and an unbound session keep the trigger as it is.
    /// </summary>
    /// <param name="trigger">The new run's trigger; the card is written into it.</param>
    /// <param name="callers">The caller.</param>
    /// <param name="launches">What started the caller's launch.</param>
    /// <param name="runs">The run that launched it.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The trigger as JSON, or the refusal.</returns>
    public static async ValueTask<Result<string>> Bound(JsonObject trigger, ICallerContextAccessor? callers, IGraphLaunchRuns? launches, IWorkflowRunStore runs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        _ = trigger.Remove(CardBoundRun.LaunchRunField);   // why: the caller of a re-run's source does not wait for the new run (issue 6086)
        _ = trigger.Remove(CardBoundRun.AskedByField);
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

        Under(trigger, parent.Value, run, launch);
        return trigger.ToJsonString();
    }

    private static void Under(JsonObject trigger, WorkflowRun parent, WorkflowRunId run, LaunchId launch)
    {
        CardBoundRun.Inherit(trigger, parent);
        if (CardBoundRun.CardOf(parent.Trigger) is not null)
        {
            trigger[CardBoundRun.AskedByField] = launch.Value;
        }

        trigger[CardBoundRun.LaunchRunField] = run.Value;   // why: the asking step waits for this run, so this run does not wait for it for the card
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

        var stamped = await launches.StampedCardOf(launch, cancellationToken).ConfigureAwait(false);
        if (stamped.IsError)
        {
            return stamped.Error;
        }

        CardBoundRun.Bind(trigger, own);
        if (stamped.Value == own)
        {
            CardBoundRun.Stamp(trigger, own);
        }

        trigger[CardBoundRun.AskedByField] = launch.Value;
        return trigger.ToJsonString();
    }

    private static Error? Refusal(JsonObject trigger, BoardCardId own) =>
        CardBoundRun.CardOf(trigger.ToJsonString()) is { } asked && asked != own
            ? SindriErrors.CardHandsOff.With($"This session belongs to the card {own.Value} and cannot start a run for another card ({asked.Value}).")
            : null;
}
