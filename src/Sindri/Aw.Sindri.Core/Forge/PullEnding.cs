namespace Aw.Sindri.Core.Forge;

/// <summary>Whether a pull request is open, and when it ended if not (issue 6811).</summary>
/// <param name="State">Open, merged or closed.</param>
/// <param name="At">When it merged or closed; null while it is open, or when the forge does not say.</param>
public sealed record PullEnding(PullState State, DateTimeOffset? At);
