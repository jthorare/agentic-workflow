using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>Best-effort forge lookup of a PR-scoped skill's remote head branch (never a protected branch or fork).</summary>
internal sealed class SkillPrResolver(IPullRequests? pulls, IForgeRepos? forgeRepos)
{
    internal async ValueTask<string?> ResolveHeadBranch(string repoPath, IReadOnlyDictionary<string, string> inputs, CancellationToken cancellationToken)
    {
        if (pulls is null || !inputs.TryGetValue(PrReference.InputKey, out var prInput))
        {
            return null;
        }

        var link = await ResolveLink(repoPath, prInput, cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            return null;
        }

        var view = await pulls.Get(link, cancellationToken).ConfigureAwait(false);
        return view.IsSuccess && IsSameRepoPushTarget(link, view.Value) ? view.Value.HeadRef : null;
    }

    private async ValueTask<string?> ResolveLink(string repoPath, string prInput, CancellationToken cancellationToken)
    {
        if (PrReference.PullLink(prInput) is { } direct)
        {
            return direct;
        }

        if (forgeRepos is null)
        {
            return null;
        }

        var repo = await forgeRepos.OfWorkspace(repoPath, cancellationToken).ConfigureAwait(false);
        return repo.IsSuccess ? PrReference.PullLink(prInput, repo.Value.Host, repo.Value.Owner, repo.Value.Name) : null;
    }

    private static bool IsSameRepoPushTarget(string link, PullView view)
    {
        if (!PrReference.IsAllowedPushTarget(view.HeadRef, view.Base))
        {
            return false;
        }

        var targetRepo = PrReference.OwnerRepoOf(link);
        return targetRepo is null
            || view.HeadRepo is not { Length: > 0 } headRepo
            || string.Equals(headRepo, targetRepo, StringComparison.OrdinalIgnoreCase);
    }
}
