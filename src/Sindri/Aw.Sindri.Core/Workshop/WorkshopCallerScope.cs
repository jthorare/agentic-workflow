namespace Aw.Sindri.Core.Workshop;

/// <summary>Authenticated caller scope passed into <see cref="WorkshopToolAuth"/>.</summary>
/// <param name="CallerKind">Caller kind label (for example 'session', 'mate', 'human').</param>
/// <param name="BoardKey">Caller's authorized board key, or null when unscoped (for example the home Mate).</param>
/// <param name="RepoKey">Caller's repo key from X-Sindri-Repo, or null when unset.</param>
/// <param name="IsConfined">True for a confined card agent restricted from cross-world comparison.</param>
public sealed record WorkshopCallerScope(
    string CallerKind,
    string? BoardKey,
    string? RepoKey,
    bool IsConfined = false);
