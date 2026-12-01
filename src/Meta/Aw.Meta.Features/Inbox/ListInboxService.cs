using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Messages;
using Aw.Meta.Core.Obligations;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.Inbox;

/// <summary>Lists the inbound messages still owed a reply, or with all, every message with its state (open, answered, dismissed or deferred), or with status, the status lines not read yet.</summary>
/// <param name="config">The team config, for the meta lane.</param>
/// <param name="messages">The messages.</param>
/// <param name="reader">The open obligations.</param>
/// <param name="clock">Decides whether a deferral is still running.</param>
internal sealed class ListInboxService(IMetaConfig config, IMessageStore messages, ObligationReader reader, TimeProvider clock) : IService<ListInboxRequest, ListInboxResponse>
{
    public async ValueTask<Result<ListInboxResponse>> Handle(ListInboxRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var team = await config.Load(cancellationToken).ConfigureAwait(false);
        var inbound = await messages.Messages(cancellationToken).ConfigureAwait(false);
        if (team.IsError || inbound.IsError)
        {
            return team.IsError ? team.Error : inbound.Error;
        }

        var now = clock.GetUtcNow();
        var open = await reader.Open(team.Value.MetaLane, now, cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        var owed = open.Value.Where(o => o.Kind == ObligationKind.Reply).Select(o => o.Key).ToHashSet(StringComparer.Ordinal);
        if (request.Status)
        {
            return await Status(inbound.Value, owed, now, cancellationToken).ConfigureAwait(false);
        }

        var items = inbound.Value
            .Select(m => Item(m, owed.Contains(m.Id.Value), now))
            .Where(i => request.All || string.Equals(i.State, InboxState.Open, StringComparison.Ordinal))
            .ToList();
        return request.Once ? await Once(items, inbound.Value, now, cancellationToken).ConfigureAwait(false) : new ListInboxResponse(items);
    }

    // A hook's view: open messages it has not shown, and a deferred one whose deferral ran out since it was shown.
    private async ValueTask<Result<ListInboxResponse>> Once(List<InboxItem> items, IReadOnlyList<InboxMessage> inbound, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var unseen = items
            .Where(i => string.Equals(i.State, InboxState.Open, StringComparison.Ordinal) && !Shown(inbound.First(m => m.Id == i.Id), now))
            .ToList();
        var marked = unseen.Count == 0 ? Results.Ok() : await messages.MarkShown([.. unseen.Select(i => i.Id)], now, cancellationToken).ConfigureAwait(false);
        return marked.IsError ? marked.Error : new ListInboxResponse(unseen);
    }

    // The status lines not read yet, marked read: reading them is all a status line ever needs (#2651).
    private async ValueTask<Result<ListInboxResponse>> Status(IReadOnlyList<InboxMessage> inbound, HashSet<string> owed, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var unread = inbound.Where(static m => m.ShownAt is null && NoticeRule.IsStatusTagged(m.Body)).ToList();
        var marked = unread.Count == 0 ? Results.Ok() : await messages.MarkShown([.. unread.Select(m => m.Id)], now, cancellationToken).ConfigureAwait(false);
        return marked.IsError ? marked.Error : new ListInboxResponse([.. unread.Select(m => Item(m, owed.Contains(m.Id.Value), now))]);
    }

    private static bool Shown(InboxMessage message, DateTimeOffset now) =>
        message.ShownAt is { } shown && !(message.Resolution is { Kind: MessageResolutionKind.Deferred, Until: { } until } && until <= now && shown < until);

    private static InboxItem Item(InboxMessage message, bool owed, DateTimeOffset now)
    {
        var deferred = InboxState.IsDeferred(message, now);
        var state = InboxState.Of(message, owed, now);
        if (message.Resolution is { NotOwner: true } && (state.StartsWith("dismissed", StringComparison.Ordinal) || state.StartsWith("deferred", StringComparison.Ordinal)))
        {
            state += " (not owner)";
        }

        return new InboxItem(
            message.Id,
            message.FromName.Length > 0 ? message.FromName : message.From,
            message.Body,
            message.At,
            message.Class.Kind.ToString(),
            state,
            deferred ? message.Resolution?.Until : null);
    }
}
