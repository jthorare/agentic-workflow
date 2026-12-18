using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Home;

/// <summary>What a Home read narrows its rows to (issue 5250): every member that is set must hold. A row with no repo or no project never matches a filter on one.</summary>
/// <param name="Project">The project, as the rows name it, or null for any.</param>
/// <param name="Repo">The repo, or null for any.</param>
/// <param name="Urgency">The urgency, or null for any.</param>
public sealed record HomeFilter(string? Project = null, RepoName? Repo = null, HomeUrgency? Urgency = null)
{
    /// <summary>Whether no member is set.</summary>
    public bool IsEmpty => Project is null && Repo is null && Urgency is null;

    /// <summary>The urgency of <paramref name="row"/>: a decision row's own, else 'blocking' when something waits behind the row (its blocks count) and 'waiting' when nothing does.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The urgency.</returns>
    public static HomeUrgency UrgencyOf(HomeRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Decision?.Urgency ?? (row.Rank.Blocks > 0 ? HomeUrgency.Blocking : HomeUrgency.Waiting);
    }

    /// <summary>Whether <paramref name="row"/> passes the filter.</summary>
    /// <param name="row">The row.</param>
    /// <returns>True when every set member holds.</returns>
    public bool Matches(HomeRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return (Project is null || string.Equals(row.Decision?.Project, Project, StringComparison.OrdinalIgnoreCase))
            && (Repo is not { } repo || (row.Repo is { } rowRepo && string.Equals(rowRepo.Value, repo.Value, StringComparison.OrdinalIgnoreCase)))
            && (Urgency is not { } urgency || UrgencyOf(row) == urgency);
    }
}
