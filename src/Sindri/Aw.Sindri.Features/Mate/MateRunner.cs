using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Replaces the Mate's session (issue 5966): the forwarder first, then the old session stops and the agent starts, on the last conversation when a record names one.
/// A resume whose agent exits at once is followed by one start on a new conversation, never by a second resume. The record of what now runs is saved.
/// The caller holds <see cref="MateStartGate"/>.
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class MateRunner(MateSeat seat, IMateForwarder forwarder, IMateStarter starter, IMateRecordStore records, MateStarts starts, MateAgents agents, ILogger<MateRunner>? log = null)
{
    private const string ResumeEnded = "This is a new conversation: the last one could not be resumed, its agent ended at once.";
    private static readonly TimeSpan _step = TimeSpan.FromMilliseconds(500);

    /// <summary>How long a resumed agent is watched before it counts as up.</summary>
    internal TimeSpan Settle { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>The saved record, or null when there is none or it can't be read.</summary>
    /// <returns>The record.</returns>
    internal MateRecord? Last() => records.Load() is { IsSuccess: true, Value: { } record } ? record : null;

    /// <summary>Retry a failed save before the keeper decides whether the live Mate needs replacing.</summary>
    internal Result<MateRecord?> LoadForKeeper()
    {
        if (starts.Unsaved is not { } pending || !Current(pending, rex: null))
        {
            return records.Load();
        }

        var saved = records.Save(pending);
        if (saved.IsError)
        {
            return saved.Error;
        }

        starts.Unsaved = null;
        return Results.Success<MateRecord?>(pending);
    }

    /// <summary>Confirms whether the Mate's seat currently holds a live process.</summary>
    internal ValueTask<MateSeatState?> Confirm(CancellationToken cancellationToken) => seat.Confirm(cancellationToken);

    /// <summary>Returns the current status when the Mate's seat holds a live process; null otherwise.</summary>
    internal async ValueTask<MateStatus?> LiveStatus(CancellationToken cancellationToken) =>
        await seat.Confirm(cancellationToken).ConfigureAwait(false) is { Alive: true } at ? seat.Status(at, forwarder, Last()) : null;

    /// <summary>Stops the session that exists and starts the Mate.</summary>
    /// <param name="resume">The record whose conversation is resumed, or null for a new conversation on purpose.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>The status of the started Mate, with the start's note; SND-MATE-003 before anything is stopped, or SND-MATE-002.</returns>
    internal ValueTask<Result<MateStatus>> Replace(MateRecord? resume, CancellationToken cancellationToken) => Replace(resume, choice: null, cancellationToken);

    /// <summary>Stops the session that exists and starts the Mate on <paramref name="choice"/> (issue 5696). That agent is watched like a resumed one, so an agent that ends at once reads as stopped.</summary>
    /// <param name="resume">The record to go on from, or null for a new conversation on purpose.</param>
    /// <param name="choice">The agent and its model; null picks it (<see cref="MateAgents.ForStart"/>).</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>As the other start.</returns>
    internal async ValueTask<Result<MateStatus>> Replace(MateRecord? resume, MateChoice? choice, CancellationToken cancellationToken)
    {
        var port = await forwarder.EnsureStarted(cancellationToken).ConfigureAwait(false);
        if (port.IsError)
        {
            return port.Error;   // the session that runs is left alone: without a forwarder a new one could not reach its tools either
        }

        var before = resume ?? Last();
        var on = choice ?? await agents.ForStart(resume, before, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();   // a start past its limit was already answered: it stops and starts nothing any more

        var launched = await LaunchAndSettle(port.Value, resume, on, choice is not null, cancellationToken).ConfigureAwait(false);
        return launched.IsError ? launched.Error : SaveAndReport(Kept(launched.Value.Record, before, on, isFresh: resume is null), launched.Value.Seat, port.Value);
    }

    /// <summary>Writes down what the owner should know about the start that just ran, after what the start itself had to say.</summary>
    /// <param name="started">The started Mate.</param>
    /// <param name="note">The line.</param>
    /// <returns>The status with the line, or why it was not saved.</returns>
    internal Result<MateStatus> Say(MateStatus started, string note)
    {
        var said = string.Equals(started.Note, ResumeEnded, StringComparison.Ordinal) ? $"{note} {ResumeEnded}" : note;
        if (Last() is { } record && records.Save(record with { Note = said }) is { IsError: true } unsaved)
        {
            return unsaved.Error;
        }

        return started with { Note = said };
    }

    /// <summary>Whether the saved Mate belongs to the listener in this process.</summary>
    internal bool Current(MateRecord record, MateRexBlock? rex) => record.Matches(forwarder, rex);

    private async ValueTask<Result<(MateRecord Record, MateSeatState Seat)>> LaunchAndSettle(int port, MateRecord? resume, MateChoice? on, bool watchStart, CancellationToken cancellationToken)
    {
        var started = await Start(port, resume, on, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            return started.Error;
        }

        var record = started.Value;
        var resumed = resume is not null && record.Note is null;
        var at = resumed || watchStart ? await Settled(cancellationToken).ConfigureAwait(false) : await Started(cancellationToken).ConfigureAwait(false);
        if (!resumed || at.Alive)
        {
            return (record, at);
        }

        started = await Start(port, resume: null, on, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            return started.Error;
        }

        at = watchStart ? await Settled(cancellationToken).ConfigureAwait(false) : await Started(cancellationToken).ConfigureAwait(false);
        return (started.Value with { Note = ResumeEnded }, at);
    }

    private async ValueTask<Result<MateRecord>> Start(int port, MateRecord? resume, MateChoice? on, CancellationToken cancellationToken)
    {
        await seat.Stop(cancellationToken).ConfigureAwait(false);
        var started = await starter.Start(port, resume, on, cancellationToken).ConfigureAwait(false);
        if (!started.IsError)
        {
            starts.Last = agents.Clock.GetUtcNow();
            starts.SwitchWaits = false;
        }

        return started;
    }

    // What the start itself doesn't know: the model it was given, the agents that are out, and the conversations with the other agents. A new conversation on purpose leaves those behind.
    private static MateRecord Kept(MateRecord started, MateRecord? before, MateChoice? on, bool isFresh) => started with
    {
        Model = on?.Model,
        Effort = on?.Effort,
        Picked = on?.Picked == true,
        Resent = before?.Resent,
        Out = Without(before?.Out, started.Agent?.Value),
        Others = OthersOf(started.Agent?.Value, before, isFresh),
    };

    private static Dictionary<string, SessionId>? OthersOf(string? current, MateRecord? before, bool isFresh) =>
        isFresh || before is null ? null : Without(WithCurrent(before), current);

    private static IReadOnlyDictionary<string, SessionId>? WithCurrent(MateRecord before) => before is { Agent: { } agent, Conversation: { } conversation }
        ? new Dictionary<string, SessionId>(before.Others ?? new Dictionary<string, SessionId>(StringComparer.Ordinal), StringComparer.Ordinal) { [agent.Value] = conversation }
        : before.Others;

    private static Dictionary<string, T>? Without<T>(IReadOnlyDictionary<string, T>? all, string? agent) =>
        all?.Where(p => !string.Equals(p.Key, agent, StringComparison.Ordinal)).ToDictionary(StringComparer.Ordinal) is { Count: > 0 } left ? left : null;

    private Result<MateStatus> SaveAndReport(MateRecord record, MateSeatState at, int port)
    {
        record = record with { ForwarderPort = port, Launch = forwarder.Launch };
        var saved = records.Save(record);   // wanted: only the keeper's look records an ended Mate, so one early read can't lose it for good
        starts.Unsaved = saved.IsError ? record : null;
        if (saved.IsError)
        {
            if (log is not null)
            {
                LogSaveFailed(log, saved.Error.Code, saved.Error.Message);
            }

            return saved.Error;
        }

        return seat.Status(at, forwarder, record);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Mate started but its record could not be saved: {Code} {Detail}")]
    private static partial void LogSaveFailed(ILogger logger, string code, string detail);

    // An agent that refuses the conversation it was told to resume ends within a second or two of its start.
    private async ValueTask<MateSeatState> Settled(CancellationToken cancellationToken)
    {
        var clock = agents.Clock;
        var until = clock.GetUtcNow() + Settle;   // by the clock: a slow host read must not stretch the wait
        while (clock.GetUtcNow() < until)
        {
            await Task.Delay(_step, clock, cancellationToken).ConfigureAwait(false);
            if (await seat.Confirm(cancellationToken).ConfigureAwait(false) is { Alive: false } ended)
            {
                return ended;
            }
        }

        return await Started(cancellationToken).ConfigureAwait(false);
    }

    // Right after a start: a host that does not answer is no sign that the new agent ended, so it counts as up and no second one is started.
    private async ValueTask<MateSeatState> Started(CancellationToken cancellationToken) =>
        await seat.Confirm(cancellationToken).ConfigureAwait(false) ?? MateSeatState.Unseen;
}
