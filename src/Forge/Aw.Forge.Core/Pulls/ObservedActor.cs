namespace Aw.Forge.Core.Pulls;

/// <summary>Who wrote something, from the forge's authenticated fields. A login or display name alone proves nothing.</summary>
/// <param name="Id">The account's immutable id (0 when the forge gave none).</param>
/// <param name="Login">The login, for display only.</param>
/// <param name="Kind">A user, a bot account, or missing (a deleted account, no attribution).</param>
/// <param name="AppId">The GitHub App the forge says acted, when it says so (performed_via_github_app); null otherwise.</param>
/// <param name="AppSlug">That App's slug, for display only.</param>
public sealed record ObservedActor(long Id, string Login, ActorKind Kind, long? AppId, string? AppSlug);
