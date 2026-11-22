using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.MessageRowState;

/// <summary>
/// Done on a Messages row and its return (messages spec §7.2 "Done and return", W9; decision 13): Done appends Home's home.row.done; a new message that
/// reaches me (a mention, a DM, a reply in my thread; never a reaction) brings a Done row back with home.row.revived. Done writes nothing to Slack. No route
/// reaches it until Home's A2 maps POST /sindri/home/rows/{id}/done onto it; the sync calls <see cref="Revive"/> on each new message.
/// </summary>
/// <param name="writes">Reads the row and appends its events.</param>
internal sealed class DoneMessageRow(HomeRowWrites writes)
{
    /// <summary>Marks the row Done.</summary>
    /// <param name="row">The Messages row.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The event's sequence, SND-HOME-002, SND-CLI-003 for a row that is not a Messages row, or SND-API-001 without the lease.</returns>
    public async ValueTask<Result<long>> Done(HomeRowId row, CancellationToken cancellationToken)
    {
        var found = await writes.Row(row, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var version = found.Value.Version + 1;
        return await writes.Append(EventTypes.HomeRowDone, new HomeRowDone(row, version, At: null), row, version, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Brings a Done row back when <paramref name="address"/> says the new message reaches me (<see cref="MessageTriage.ReturnsAfterDone"/>).</summary>
    /// <param name="row">The Messages row.</param>
    /// <param name="address">How the new message reaches me.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when the row came back; false when it was not Done or the message does not bring it back.</returns>
    public async ValueTask<Result<bool>> Revive(HomeRowId row, MessageAddress address, CancellationToken cancellationToken)
    {
        var found = await writes.Row(row, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var done = new ThreadRow(row.Value, ConversationKind.Dm, string.Empty, Newest: default) { Done = found.Value.State == HomeState.Done };
        if (!MessageTriage.ReturnsAfterDone(done, address))
        {
            return false;
        }

        var version = found.Value.Version + 1;
        var appended = await writes.Append(EventTypes.HomeRowRevived, new HomeRowRevived(row, version), row, version, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Results.Success(value: true);
    }
}
