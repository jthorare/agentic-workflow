using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Meta.Core;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Messages;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.InboxDismiss;

/// <summary>Closes a message's reply obligation without a reply, keeping the reason; with NotOwner it also stores the not-owner mark (#4608).</summary>
/// <param name="messages">Stores the resolution.</param>
/// <param name="obligations">Writes obligation.closed; null to write none.</param>
internal sealed class DismissInboxService(IMessageStore messages, ObligationEventWriter? obligations = null) : IService<DismissInboxRequest, DismissInboxResponse>
{
    // The stored reason of a not-owner dismissal given without one.
    internal const string NotOwnerReason = "not the owner of this pull request";

    public async ValueTask<Result<DismissInboxResponse>> Handle(DismissInboxRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        // Only a reply that is owed now closes: a second dismiss, an answered message and a notice were never open, or closed already.
        var owed = obligations is not null && await obligations.IsOwed(request.Id.Value, cancellationToken).ConfigureAwait(false);
        var stored = await Stored(request.Id, cancellationToken).ConfigureAwait(false);
        if (request.NotOwner && stored is not null && stored.Class.Kind != MessageKind.Ready)
        {
            return MetaErrors.Invalid.With($"--not-owner marks a ready; message {request.Id.Value} is not one");
        }

        var resolution = ResolutionOf(request, stored);
        var resolved = await messages.Resolve(request.Id, resolution, cancellationToken).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        if (owed && obligations is not null)
        {
            await WriteClosed(obligations, request, cancellationToken).ConfigureAwait(false);
        }

        return new DismissInboxResponse(request.Id);
    }

    // The resolution replaces the stored one, but the not-owner mark sticks once a message has it: a later plain dismiss keeps it (#4623).
    private static MessageResolution ResolutionOf(DismissInboxRequest request, InboxMessage? stored)
    {
        var reason = request.NotOwner && string.IsNullOrWhiteSpace(request.Reason) ? NotOwnerReason : request.Reason.Trim();
        return new MessageResolution(MessageResolutionKind.Dismissed, reason) { NotOwner = request.NotOwner || stored?.Resolution is { NotOwner: true } };
    }

    private async ValueTask<InboxMessage?> Stored(MessageId id, CancellationToken cancellationToken)
    {
        var all = await messages.Messages(cancellationToken).ConfigureAwait(false);
        return all.IsSuccess ? all.Value.FirstOrDefault(m => m.Id == id) : null;
    }

    private async ValueTask WriteClosed(ObligationEventWriter writer, DismissInboxRequest request, CancellationToken cancellationToken)
    {
        var all = await messages.Messages(cancellationToken).ConfigureAwait(false);
        if (all.IsSuccess && all.Value.FirstOrDefault(m => m.Id == request.Id) is { } message)
        {
            var who = message.FromName.Length > 0 ? message.FromName : message.From;
            await writer.Closed(message.Id.Value, who, cancellationToken).ConfigureAwait(false);
        }
    }
}
