using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features;

/// <summary>The profile repos cloned from a board's 'owner/name' (issue 6468), for <see cref="Core.Boards.BoardSessionScope.MatchesRepo"/>.</summary>
internal static class BoardRepoClones
{
    internal static IReadOnlySet<string>? Of(string? boardRepo, IReadOnlyList<RepoEntry> repos, IRepoOrigins? origins) =>
        boardRepo is null || origins is null ? null : GitHubPlaces.ClonesOf(boardRepo, Paths(repos), origins);

    internal static Dictionary<string, string> Paths(IReadOnlyList<RepoEntry> repos) => repos.ToDictionary(static r => r.Name, static r => r.Path, StringComparer.OrdinalIgnoreCase);

    internal static async ValueTask<IReadOnlyList<RepoEntry>> Repos(IApprovedProfile? approvals, CancellationToken cancellationToken)
    {
        if (approvals is null)
        {
            return [];
        }

        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        return approved.IsSuccess && approved.Value is { } loaded ? loaded.Profile.Repos ?? [] : [];
    }
}
