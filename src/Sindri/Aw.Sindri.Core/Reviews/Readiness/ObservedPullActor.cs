namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>Who wrote something, from the forge's authenticated fields only.</summary>
/// <param name="AccountId">The account's immutable id; 0 when the forge gave none.</param>
/// <param name="Login">The login, for display only: never compared.</param>
/// <param name="IsBot">Whether the forge says the account is a bot.</param>
/// <param name="AppId">The App the forge says acted (performed_via_github_app), or null.</param>
public sealed record ObservedPullActor(long AccountId, string Login, bool IsBot, long? AppId);
