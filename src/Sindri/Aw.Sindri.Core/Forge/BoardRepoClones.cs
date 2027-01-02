using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.Forge;

/// <summary>The profile repos cloned from a board's 'owner/name' (issue 6468), for <see cref="BoardSessionScope.MatchesRepo"/>.</summary>
public static class BoardRepoClones
{
    /// <summary>The names of the profile repos cloned from the board's repo.</summary>
    /// <param name="boardRepo">The board's 'owner/name', or null.</param>
    /// <param name="repos">The profile's repos.</param>
    /// <param name="origins">Where each was cloned from; null matches by name only.</param>
    /// <returns>Their names, or null when there is nothing to match by.</returns>
    public static IReadOnlySet<string>? Of(string? boardRepo, IReadOnlyList<RepoEntry> repos, IRepoOrigins? origins) =>
        boardRepo is null || origins is null ? null : GitHubPlaces.ClonesOf(boardRepo, Paths(repos), origins);

    /// <summary>Each profile repo's checkout, by name.</summary>
    /// <param name="repos">The profile's repos.</param>
    /// <returns>The checkouts; the name's case doesn't matter.</returns>
    public static IReadOnlyDictionary<string, string> Paths(IReadOnlyList<RepoEntry> repos)
    {
        ArgumentNullException.ThrowIfNull(repos);
        return repos.ToDictionary(static r => r.Name, static r => r.Path, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The live profile's repos.</summary>
    /// <param name="approvals">The profile, or null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The repos; none when there is no profile to read.</returns>
    public static async ValueTask<IReadOnlyList<RepoEntry>> Repos(IApprovedProfile? approvals, CancellationToken cancellationToken)
    {
        if (approvals is null)
        {
            return [];
        }

        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        return approved.IsSuccess && approved.Value is { } loaded ? loaded.Profile.Repos ?? [] : [];
    }
}
