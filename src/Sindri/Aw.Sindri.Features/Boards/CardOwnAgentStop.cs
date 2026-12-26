using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Ends one launch of the card's own agent for a step that waits, only when the agent is at rest: never in a turn, never while it asks or is asked
/// something. Whatever can't be told counts as not at rest. Its conversation is kept, and the card's history says why it stopped.
/// </summary>
internal sealed class CardOwnAgentStop(CardAgentProof proof, ICardWakes wakes, ILaunchFiles files, ISessionSnapshot snapshot, ISessionMessages messages, ILauncher launcher,
    ICardWakeHistory history)
{
    private static readonly TimeSpan _typed = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _fresh = TimeSpan.FromMinutes(1);

    /// <summary>The sentence the step waits with, or null when this launch is in the way no more.</summary>
    internal async ValueTask<Result<string?>> Waits((BoardCardId Card, WorkflowRunId Run) by, LaunchId launch, LaunchRow? row, CancellationToken cancellationToken)
    {
        var (stands, sentence) = Standing(row);
        if (stands)
        {
            return Sentence(sentence);
        }

        var busy = await Busy(by.Card, row!, cancellationToken).ConfigureAwait(false);   // why: a missing row stands as starting
        if (busy.IsError || busy.Value is not null)
        {
            return busy;
        }

        // why: a stop that succeeds is the proof that the agent is gone; it also ends one that was ended as idle and may still run
        var stopped = await launcher.Stop(launch, cancellationToken).ConfigureAwait(false);
        if (stopped.IsSuccess && row!.Live)   // why: the same
        {
            _ = await history.RecordStop(by.Card, launch.Value, by.Run.Value, cancellationToken).ConfigureAwait(false);
        }

        return Sentence(stopped.IsError ? CardWaits.Stopping : null);
    }

    // what the row alone says: the agent is starting, or there is none to stop
    private (bool Stands, string? Sentence) Standing(LaunchRow? row)
    {
        if (row is null || LaunchRules.InFlight(row, proof.Now))
        {
            return (true, CardWaits.Starting);
        }

        return (row.State == LaunchState.Failed || !row.StartedProcess || proof.Over(row), null);
    }

    private static Result<string?> Sentence(string? sentence) => Results.Success(sentence);

    private async ValueTask<Result<string?>> Busy(BoardCardId card, LaunchRow row, CancellationToken cancellationToken)
    {
        if (files.TakenOver(row.Id))
        {
            return Sentence(CardWaits.Held);
        }

        if (files.OwnerPromptedAt(row.Id) is { } typed && proof.Now - typed < _typed)
        {
            return Sentence(CardWaits.Typing);
        }

        var open = await wakes.Open(card, cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        // why: a start with no words is kept too, and nothing of it is ever typed
        if (open.Value.Any(static w => w.State == CardWakeState.Dispatched || (w.State == CardWakeState.Waiting && !w.Failed && w.Payload.Length > 0)))
        {
            return Sentence(CardWaits.Text);
        }

        return Sentence(row.Live ? Working(row.Id) : null);
    }

    // why: the hooks say that a turn ended, the last scan of the sessions says whether the agent asks something; both have to say it rests
    private string? Working(LaunchId launch)
    {
        if (files.BackgroundRunning(launch))
        {
            return CardWaits.Background;
        }

        var seen = snapshot.Current is { } current && proof.Now - current.ObservedAt <= _fresh ? current.Sessions.FirstOrDefault(s => s.LaunchId == launch) : null;
        if (files.OwnerWaiting(launch) || seen?.State == SessionState.Asking)
        {
            return CardWaits.Asking;
        }

        return AtRest(launch, seen) ? null : CardWaits.Turn;
    }

    private bool AtRest(LaunchId launch, ObservedSession? seen) =>
        seen is { State: SessionState.Idle, Estimated: false } && !files.ToolRunning(launch) && files.ReportsTurnEnds(launch)
            && (files.TurnEndedAt(launch) ?? files.TurnFailedAt(launch)) is { } ended && !Typed(launch, ended);

    // a message typed in after the turn ended starts another one; after a restart the time of the last one is the start, so it counts for a short while only
    private bool Typed(LaunchId launch, DateTimeOffset ended) => messages.DeliveredAt(launch) is { } at && at > ended && proof.Now - at < _fresh;
}
