using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Whether a card's agent is at rest, so that a waiting step may end it: never in a turn, never while it asks or is asked something, never while a
/// person is at its terminal. Whatever can't be told counts as not at rest.
/// </summary>
internal sealed class CardAgentRest(CardAgentProof proof, ICardWakes wakes, ILaunchFiles files, ISessionSnapshot snapshot, ISessionMessages messages, TerminalInputTimes input)
{
    private static readonly TimeSpan _typed = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _unsent = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _firstTurn = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _left = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan _fresh = TimeSpan.FromMinutes(1);

    /// <summary>What the step waits for, or null when the agent rests.</summary>
    internal async ValueTask<Result<string?>> Busy(BoardCardId card, LaunchRow row, CancellationToken cancellationToken)
    {
        if (files.TakenOver(row.Id))
        {
            return Results.Success<string?>(CardWaits.Held);
        }

        if (files.OwnerPromptedAt(row.Id) is { } typed && proof.Now - typed < _typed)
        {
            return Results.Success<string?>(CardWaits.Typing);
        }

        var waiting = await TextWaits(card, row.Live, cancellationToken).ConfigureAwait(false);
        if (waiting.IsError || waiting.Value)
        {
            return waiting.IsError ? waiting.Error : Results.Success<string?>(CardWaits.Text);
        }

        // why: a row that is not live may still have its session, unless a fresh scan shows none
        return Results.Success(row.Live || !Gone(row) ? Working(row) : null);
    }

    /// <summary>
    /// What keeps a person's own press from ending the agent (issue 5696), and whether a command of it runs in the background. The person is there, so an open
    /// terminal and a prompt of a moment ago are no reason to wait; a turn, a question and unsent text still are.
    /// </summary>
    /// <param name="card">The card.</param>
    /// <param name="row">The agent's launch.</param>
    /// <param name="request">The press's own request, which may wait from an earlier try.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    internal async ValueTask<Result<(string? Waits, bool Background)>> Press(BoardCardId card, LaunchRow row, string request, CancellationToken cancellationToken)
    {
        var open = await wakes.Open(card, cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        if (open.Value.Any(w => !string.Equals(w.Request, request, StringComparison.Ordinal) && Unsettled(w, row.Live)))
        {
            return (CardWaits.Text, false);
        }

        var seen = Scanned()?.Sessions.FirstOrDefault(s => CardAgentProof.Is(s, row));
        return row.Live
            ? (Pressed(row, seen), files.BackgroundRunning(row.Id))
            : (proof.Over(row) ? null : InSession(seen), false);
    }

    // why: what waits for an ended agent goes into the first message of the new one
    private static bool Unsettled(CardWake wake, bool live) =>
        wake.State is CardWakeState.Uncertain or CardWakeState.Dispatched || (live && wake is { State: CardWakeState.Waiting, Failed: false, Payload.Length: > 0 });

    // why: an end that was recorded as idle stops nothing, so its session may have gone on
    private static string? InSession(ObservedSession? seen) => seen?.State switch
    {
        SessionState.Asking => CardWaits.Asking,
        SessionState.Running => CardWaits.Turn,
        SessionState.Idle or SessionState.Unknown or null => null,
        _ => throw new System.Diagnostics.UnreachableException(),
    };

    private string? Pressed(LaunchRow row, ObservedSession? seen)
    {
        if (files.TakenOver(row.Id))
        {
            return CardWaits.Held;
        }

        if (files.OwnerWaiting(row.Id) || seen?.State == SessionState.Asking)
        {
            return CardWaits.Asking;
        }

        return files.ReportsTurnEnds(row.Id) ? Unsent(row, seen) ?? Turn(row, seen) : ByScan(row, seen);
    }

    // why: only Claude Code reports the end of its turn; of another agent the scan alone says it, and a guess from its transcript's age says nothing
    private string? ByScan(LaunchRow row, ObservedSession? seen)
    {
        if (seen?.State == SessionState.Running || files.ToolRunning(row.Id))
        {
            return CardWaits.Turn;
        }

        if (seen is not { State: SessionState.Idle, Estimated: false })
        {
            return CardWaits.Unknown;
        }

        // why: the agent became idle after the last key, so that line was sent
        return input.At(seen.Ref, row.Id) is { } at && at > seen.Since && proof.Now - at < _unsent ? CardWaits.Unsent : null;
    }

    // why: a start with no words is kept too, and nothing of it is ever typed. A waiting message can be typed only into
    // a live agent, and a column's line only when no run of the card is open; a step that waited for one of those would wait for ever.
    private async ValueTask<Result<bool>> TextWaits(BoardCardId card, bool live, CancellationToken cancellationToken)
    {
        var open = await wakes.Open(card, cancellationToken).ConfigureAwait(false);
        return open.IsError ? open.Error
            : open.Value.Any(w => w.State == CardWakeState.Dispatched || (w.State == CardWakeState.Waiting && !w.Failed && w.Payload.Length > 0 && live && !CardColumnLines.Is(w)));
    }

    // why: the hooks say that a turn ended, the last scan of the sessions says whether the agent asks something; both have to say it rests
    private string? Working(LaunchRow row)
    {
        var launch = row.Id;
        if (files.BackgroundRunning(launch))
        {
            return CardWaits.Background;
        }

        var seen = Scanned()?.Sessions.FirstOrDefault(s => CardAgentProof.Is(s, row));
        if (files.OwnerWaiting(launch) || seen?.State == SessionState.Asking)
        {
            return CardWaits.Asking;
        }

        return Person(row, seen) ?? Turn(row, seen);
    }

    // why: a scan from before the agent ended, or was asked for, can't list what came after it
    private bool Gone(LaunchRow row) => Scanned() is { } current && current.ObservedAt >= (row.Ended?.At ?? row.RequestedAt) && CardAgentProof.Missing(current, row);

    private SessionSnapshot? Scanned() => snapshot.Current is { } current && proof.Now - current.ObservedAt <= _fresh ? current : null;

    private string? Person(LaunchRow row, ObservedSession? seen)
    {
        var launch = row.Id;
        // why: a window that was left open and not typed in for long holds no seat
        if (seen is { Host.Tmux.AttachedClients: > 0 } && proof.Now - new[] { input.At(seen.Ref, launch), files.OwnerPromptedAt(launch), row.RequestedAt }.Max() < _left)
        {
            return CardWaits.Held;
        }

        return Unsent(row, seen);
    }

    private string? Unsent(LaunchRow row, ObservedSession? seen) =>
        seen is not null && input.At(seen.Ref, row.Id) is { } at && at > (files.OwnerPromptedAt(row.Id) ?? DateTimeOffset.MinValue) && proof.Now - at < _unsent ? CardWaits.Unsent : null;

    private string? Turn(LaunchRow row, ObservedSession? seen)
    {
        var launch = row.Id;
        if (AtRest(row, seen))
        {
            return null;
        }

        var ended = Ended(row);
        var works = seen?.State == SessionState.Running || files.ToolRunning(launch) || (ended is { } at && Typed(launch, at));
        return works ? CardWaits.Turn : CardWaits.Unknown;
    }

    private bool AtRest(LaunchRow row, ObservedSession? seen) =>
        seen is { State: SessionState.Idle, Estimated: false } && !files.ToolRunning(row.Id) && files.ReportsTurnEnds(row.Id)
            && Ended(row) is { } ended && !Typed(row.Id, ended);

    // why: an agent that was started or resumed with no words ends no turn; after a while it counts as one that rests since its start
    private DateTimeOffset? Ended(LaunchRow row) =>
        files.TurnEndedAt(row.Id) ?? files.TurnFailedAt(row.Id)
            ?? (files.PromptedAt(row.Id) is null && proof.Now - row.RequestedAt >= _firstTurn ? row.RequestedAt : null);

    // a message typed in after the turn ended starts another one; after a restart the time of the last one is the start, so it counts for a short while only
    private bool Typed(LaunchId launch, DateTimeOffset ended) => messages.DeliveredAt(launch) is { } at && at >= ended && proof.Now - at < _unsent;
}
