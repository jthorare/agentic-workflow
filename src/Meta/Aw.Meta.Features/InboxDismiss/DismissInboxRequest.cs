using Aw.Meta.Core.Ids;

namespace Aw.Meta.Features.InboxDismiss;

/// <summary>The DismissInbox request: close a reply obligation without replying.</summary>
/// <param name="Id">The message.</param>
/// <param name="Reason">Why no reply is needed; may be blank with <paramref name="NotOwner"/>.</param>
/// <param name="NotOwner">Also mark the message "its sender is not the owner of this pull request": a ready so marked never owns the pull request's readies and is no proof for it (#4608).</param>
public sealed record DismissInboxRequest(MessageId Id, string Reason, bool NotOwner = false);
