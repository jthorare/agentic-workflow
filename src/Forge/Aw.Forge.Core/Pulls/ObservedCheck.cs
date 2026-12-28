namespace Aw.Forge.Core.Pulls;

/// <summary>One check run or commit status on the pinned head.</summary>
/// <param name="Name">The check's name (a status's context).</param>
/// <param name="IsStatus">Whether it is a commit status rather than a check run.</param>
/// <param name="AppId">The GitHub App that reported a check run; null for a status.</param>
/// <param name="AppSlug">That App's slug, for display only.</param>
/// <param name="Conclusion">success, failure, neutral, skipped, cancelled, timed_out, action_required, or pending while it has none.</param>
/// <param name="Sha">The commit it ran on.</param>
/// <param name="CompletedAt">When it finished, or null.</param>
public sealed record ObservedCheck(string Name, bool IsStatus, long? AppId, string? AppSlug, string Conclusion, string Sha, DateTimeOffset? CompletedAt)
{
    /// <summary>Whether a newer run of the same workflow replaced it, so a pull request's page no longer counts it.</summary>
    public bool Replaced { get; init; }
}
