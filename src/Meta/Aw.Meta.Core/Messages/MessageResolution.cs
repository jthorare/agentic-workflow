namespace Aw.Meta.Core.Messages;

/// <summary>A reply obligation set aside without a reply.</summary>
/// <param name="Kind">Dismissed or deferred.</param>
/// <param name="Reason">Why.</param>
/// <param name="Until">When a deferred obligation reopens.</param>
public sealed record MessageResolution(MessageResolutionKind Kind, string Reason, DateTimeOffset? Until = null)
{
    /// <summary>
    /// Whether a dismissed ready is marked "its sender is not the owner of this pull request" (`inbox-dismiss --not-owner`, #4608):
    /// the ready never owns the pull request's readies and is no proof for it. A plain dismissal leaves it false.
    /// </summary>
    public bool NotOwner { get; init; }
}
