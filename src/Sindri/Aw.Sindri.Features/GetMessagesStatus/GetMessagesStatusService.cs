using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.GetMessagesStatus;

/// <summary>
/// The sync status (messages spec §8.2, §5.3): the path ('poll' in Release 1), the header's words, the last read (the newest 'messages.synced' event), the
/// gap count from messages.db, the scopes and the rate-limit words. It holds no message text, so a session reads it whole.
/// </summary>
/// <param name="connections">The connection store, for slack:messages.</param>
/// <param name="ledger">The ledger, for the last read.</param>
/// <param name="store">messages.db, for the gap count.</param>
/// <param name="clock">Now and the owner's time zone.</param>
internal sealed class GetMessagesStatusService(IConnectionStore connections, ILedgerReader ledger, IMessagesStore store, TimeProvider clock) : IService<GetMessagesStatusRequest, GetMessagesStatusResponse>
{
    internal const string Path = "poll";

    public async ValueTask<Result<GetMessagesStatusResponse>> Handle(GetMessagesStatusRequest request, CancellationToken cancellationToken)
    {
        var connected = await MessagesConnectionLookup.Find(connections, cancellationToken).ConfigureAwait(false);
        if (connected.IsError)
        {
            return connected.Error;
        }

        var synced = await ledger.Latest(EventTypes.MessagesSynced, cancellationToken).ConfigureAwait(false);
        if (synced.IsError)
        {
            return synced.Error;
        }

        var summary = await store.Summary(cancellationToken).ConfigureAwait(false);
        if (summary.IsError)
        {
            return summary.Error;
        }

        var lastRead = synced.Value?.Envelope.OccurredAt;
        var state = MessagesSyncWords.Of(connected.Value is not null, lastRead, clock.GetUtcNow(), clock.LocalTimeZone);
        return new GetMessagesStatusResponse(Path, state, lastRead, summary.Value?.Gaps ?? 0, [], RateLimit: null);
    }
}
