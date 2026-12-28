namespace Aw.Forge.Core.Pulls;

/// <summary>Whether a pull request is open, and when it ended if not.</summary>
/// <param name="Status">Open, merged or closed.</param>
/// <param name="At">When it merged or closed; null while it is open, or when the forge does not say.</param>
public sealed record PullEnd(PullStatus Status, DateTimeOffset? At);
