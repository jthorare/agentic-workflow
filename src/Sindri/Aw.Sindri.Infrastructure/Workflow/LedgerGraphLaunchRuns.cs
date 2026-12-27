using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary>
/// Which graph run launched a session, read from the ledger and never from views.db, whose projector may lag: an agent node's 'launch.started' names its run (PR 7).
/// The session starts a moment before that row is written, so a launch with no such row is "no run" only when its rows say a person or a recipe asked for it
/// ('item.open-requested', or a recipe's instance on 'launch.failed'). Otherwise the answer is an error: a run started then would carry no board card and no loop guard.
/// </summary>
/// <param name="ledger">The ledger, read-only.</param>
/// <param name="events">Reads a payload.</param>
internal sealed class LedgerGraphLaunchRuns(ILedgerReader ledger, EventFactory events) : IGraphLaunchRuns
{
    public async ValueTask<Result<WorkflowRunId?>> RunOf(LaunchId launch, CancellationToken cancellationToken)
    {
        var outcome = await ledger.ByKey($"launch.outcome:{launch.Value}", cancellationToken).ConfigureAwait(false);
        if (outcome.IsError)
        {
            return outcome.Error;
        }

        if (outcome.Value is { } recorded && string.Equals(recorded.Envelope.Type, EventTypes.LaunchStarted, StringComparison.Ordinal))
        {
            return Started(recorded);
        }

        if (outcome.Value is { } failed && events.Payload<LaunchFailed>(failed) is { IsSuccess: true, Value.Instance: not null })
        {
            return (WorkflowRunId?)null;   // a recipe Step's launch that was recorded as failed (a timeout) while its session lives
        }

        var clicked = await ledger.ByKey($"{EventTypes.ItemOpenRequested}:{launch.Value}", cancellationToken).ConfigureAwait(false);
        if (clicked.IsError)
        {
            return clicked.Error;
        }

        return clicked.Value is null
            ? SindriErrors.LaunchNotFound.With($"nothing says yet what started '{launch.Value}', so the run it belongs to is unknown (fix: try again in a few seconds)")
            : (WorkflowRunId?)null;
    }

    public async ValueTask<Result<BoardCardId?>> CardOf(LaunchId launch, CancellationToken cancellationToken) =>
        (await Asked(launch, cancellationToken).ConfigureAwait(false)).Map(static opened => opened?.Card);

    public async ValueTask<Result<BoardCardId?>> StampedCardOf(LaunchId launch, CancellationToken cancellationToken) =>
        (await Asked(launch, cancellationToken).ConfigureAwait(false)).Map(static opened => opened is { CardKnown: true } ? opened.Card : null);

    private async ValueTask<Result<ItemOpenRequested?>> Asked(LaunchId launch, CancellationToken cancellationToken)
    {
        // why: only what asked for the launch names its card; a card's session link can be written by any session (agent_bind)
        var asked = await ledger.ByKey($"{EventTypes.ItemOpenRequested}:{launch.Value}", cancellationToken).ConfigureAwait(false);
        if (asked.IsError || asked.Value is not { } request)
        {
            return asked.IsError ? asked.Error : Results.Success<ItemOpenRequested?>(value: null);
        }

        return events.Payload<ItemOpenRequested>(request).Map(static ItemOpenRequested? (opened) => opened);
    }

    public async ValueTask<Result<string?>> ConversationOf(LaunchId launch, CancellationToken cancellationToken)
    {
        var outcome = await ledger.ByKey($"launch.outcome:{launch.Value}", cancellationToken).ConfigureAwait(false);
        if (outcome.IsError)
        {
            return outcome.Error;
        }

        if (outcome.Value is not { } recorded || !string.Equals(recorded.Envelope.Type, EventTypes.LaunchStarted, StringComparison.Ordinal))
        {
            return (string?)null;
        }

        var started = events.Payload<LaunchStarted>(recorded);
        if (started.IsError)
        {
            return started.Error;
        }

        if (started.Value.SessionId is { } known)
        {
            return $"{started.Value.Target.Value}/{known.Value}";
        }

        // why: an agent that chooses its own session id says it after the start
        var said = await ledger.ByKey($"{EventTypes.LaunchSessionReported}:{launch.Value}", cancellationToken).ConfigureAwait(false);
        if (said.IsError || said.Value is not { } report)
        {
            return said.IsError ? said.Error : (string?)null;
        }

        return events.Payload<LaunchSessionReported>(report).Map(reported => (string?)$"{started.Value.Target.Value}/{reported.SessionId.Value}");
    }

    private Result<WorkflowRunId?> Started(LedgerEvent recorded)
    {
        var started = events.Payload<LaunchStarted>(recorded);
        if (started.IsError)
        {
            return started.Error;
        }

        if (started.Value.Run is not { } text)
        {
            return (WorkflowRunId?)null;
        }

        return WorkflowRunId.TryFrom(text, out var run)
            ? (WorkflowRunId?)run
            : SindriErrors.LaunchNotFound.With($"'{started.Value.Launch.Value}' names the run '{text}', which is no run id");
    }
}
