using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.MessageRowState;

/// <summary>
/// Plain snooze on a Messages row (messages spec §9.4; decision 13): Snooze appends Home's home.row.snoozed (unlessReplied false: "follow up if no reply"
/// is Release 2); the row wakes with home.row.woke at its time, or early when a message that reaches me arrives ("back early: new reply"). Local only:
/// nothing goes to Slack. Longest snooze: 365 days. No route reaches it until Home's A2 maps POST /sindri/home/rows/{id}/snooze onto it; Home's wake timer
/// and the sync call <see cref="Wake"/>.
/// </summary>
/// <param name="writes">Reads the row and appends its events.</param>
/// <param name="clock">The clock.</param>
internal sealed class SnoozeMessageRow(HomeRowWrites writes, TimeProvider clock)
{
    private static readonly TimeSpan _longest = TimeSpan.FromDays(365);

    /// <summary>Snoozes the row until <paramref name="until"/>.</summary>
    /// <param name="row">The Messages row.</param>
    /// <param name="until">When it wakes.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The event's sequence, SND-MSG-013 for a time in the past or over 365 days away, or the row's error.</returns>
    public async ValueTask<Result<long>> Snooze(HomeRowId row, DateTimeOffset until, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (until <= now || until - now > _longest)
        {
            return SindriErrors.MessagesSnoozeOutOfRange.With("Pick a time after now and at most 365 days away.");
        }

        var found = await writes.Row(row, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var version = found.Value.Version + 1;
        return await writes.Append(EventTypes.HomeRowSnoozed, new HomeRowSnoozed(row, version, until, UnlessReplied: false), row, version, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Wakes a snoozed row when its time has come, or when <paramref name="address"/> is a new message that reaches me.</summary>
    /// <param name="row">The Messages row.</param>
    /// <param name="address">The new message's address, or null for the timer's check.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when the row woke; false when it is not snoozed, its time has not come and nothing reached me.</returns>
    public async ValueTask<Result<bool>> Wake(HomeRowId row, MessageAddress? address, CancellationToken cancellationToken)
    {
        var found = await writes.Row(row, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var due = found.Value.SnoozeUntil is { } until && until <= clock.GetUtcNow();
        var reached = address is MessageAddress.Mention or MessageAddress.DirectMessage or MessageAddress.ReplyInMyThread;
        if (found.Value.State != HomeState.Snoozed || !(due || reached))
        {
            return false;
        }

        var version = found.Value.Version + 1;
        var appended = await writes.Append(EventTypes.HomeRowWoke, new HomeRowWoke(row, version), row, version, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Results.Success(value: true);
    }
}
