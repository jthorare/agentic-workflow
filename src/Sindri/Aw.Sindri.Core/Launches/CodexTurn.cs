namespace Aw.Sindri.Core.Launches;

/// <summary>How the newest turn of one Codex session's records ended.</summary>
/// <param name="SessionId">The session's id, or null when the records name none.</param>
/// <param name="Worktree">The working directory that was asked for.</param>
/// <param name="LimitedAt">When the turn stopped on the usage limit; null when it didn't.</param>
/// <param name="OwnAccount">True when the records are under the owner's own sign-in, whose usage figures Sindri reads.</param>
public sealed record CodexTurn(string? SessionId, string Worktree, DateTimeOffset? LimitedAt, bool OwnAccount);
