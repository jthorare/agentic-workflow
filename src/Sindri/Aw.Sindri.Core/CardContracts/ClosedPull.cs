namespace Aw.Sindri.Core.CardContracts;

/// <summary>What a stored closed or merged PR record says: whether it merged, and the PR's head commit sha when it merged (issue 5336).</summary>
/// <param name="Merged">True when the PR merged; false when it closed without merging.</param>
/// <param name="HeadSha">The PR's head commit sha when <paramref name="Merged"/> is true and the record stored one; null otherwise.</param>
public sealed record ClosedPull(bool Merged, string? HeadSha = null);
