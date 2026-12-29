using Aw.Kernel;
using Aw.Sindri.Core.Mate;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Replaces the Mate's session (issue 5966): the forwarder first, then the old session stops and the agent starts, on the last conversation when a record names one.
/// A resume whose agent exits at once is followed by one start on a new conversation, never by a second resume. The record of what now runs is saved.
/// The caller holds <see cref="MateStartGate"/>.
/// </summary>
internal sealed partial class MateRunner(MateSeat seat, IMateForwarder forwarder, IMateStarter starter, IMateRecordStore records, TimeProvider clock, MateStarts starts, ILogger<MateRunner>? log = null)
{
    private const string ResumeEnded = "This is a new conversation: the last one could not be resumed, its agent ended at once.";
    private static readonly TimeSpan _step = TimeSpan.FromMilliseconds(500);

    /// <summary>How long a resumed agent is watched before it counts as up.</summary>
    internal TimeSpan Settle { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>The saved record, or null when there is none or it can't be read.</summary>
    /// <returns>The record.</returns>
    internal MateRecord? Last() => records.Load() is { IsSuccess: true, Value: { } record } ? record : null;

    /// <summary>Stops the session that exists and starts the Mate.</summary>
    /// <param name="resume">The record whose conversation is resumed, or null for a new conversation on purpose.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>The status of the started Mate, with the start's note; SND-MATE-003 before anything is stopped, or SND-MATE-002.</returns>
    internal async ValueTask<Result<MateStatus>> Replace(MateRecord? resume, CancellationToken cancellationToken)
    {
        var port = await forwarder.EnsureStarted(cancellationToken).ConfigureAwait(false);
        if (port.IsError)
        {
            return port.Error;   // the session that runs is left alone: without a forwarder a new one could not reach its tools either
        }

        cancellationToken.ThrowIfCancellationRequested();   // a start past its limit was already answered: it stops and starts nothing any more

        await seat.Stop(cancellationToken).ConfigureAwait(false);
        var started = await starter.Start(port.Value, resume, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            return started.Error;
        }

        starts.Last = clock.GetUtcNow();
        var record = started.Value;
        var resumed = resume is not null && record.Note is null;
        var at = resumed ? await Settled(cancellationToken).ConfigureAwait(false) : await Started(cancellationToken).ConfigureAwait(false);
        if (resumed && !at.Alive)
        {
            await seat.Stop(cancellationToken).ConfigureAwait(false);
            started = await starter.Start(port.Value, resume: null, cancellationToken).ConfigureAwait(false);
            if (started.IsError)
            {
                return started.Error;
            }

            starts.Last = clock.GetUtcNow();
            record = started.Value with { Note = ResumeEnded };
            at = await Started(cancellationToken).ConfigureAwait(false);
        }

        return SaveAndReport(record, at, port.Value);
    }

    private Result<MateStatus> SaveAndReport(MateRecord record, MateSeatState at, int port)
    {
        var saved = records.Save(record);   // wanted: only the keeper's look records an ended Mate, so one early read can't lose it for good
        if (saved.IsError)
        {
            if (log is not null)
            {
                LogSaveFailed(log, saved.Error.Code, saved.Error.Message);
            }

            return saved.Error;
        }

        return seat.Status(at, port) with { Note = at.Alive ? record.Note : null };
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Mate started but its record could not be saved: {Code} {Detail}")]
    private static partial void LogSaveFailed(ILogger logger, string code, string detail);

    // An agent that refuses the conversation it was told to resume ends within a second or two of its start.
    private async ValueTask<MateSeatState> Settled(CancellationToken cancellationToken)
    {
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
