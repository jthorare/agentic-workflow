using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>Best-effort forge lookup of a PR-scoped skill's remote head branch (never a protected branch or fork).</summary>
internal sealed class SkillPrResolver(IPullRequests? pulls, IForgeRepos? forgeRepos)
{
    internal async ValueTask<string?> ResolveHeadBranch(string repoPath, IReadOnlyDictionary<string, string> inputs, CancellationToken cancellationToken)
    {
        var result = await ResolveForLaunch(repoPath, inputs, cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? result.Value : null;
    }

    // A qualified PR needs a verified checkout even when head branch lookup is unavailable.
    internal async ValueTask<Result<string?>> ResolveForLaunch(string repoPath, IReadOnlyDictionary<string, string> inputs, CancellationToken cancellationToken)
    {
        if (!inputs.TryGetValue(PrReference.InputKey, out var prInput))
        {
            return Results.Success<string?>(value: null);
        }

        var link = await ResolveLink(repoPath, prInput, cancellationToken).ConfigureAwait(false);
        if (link is null && PrReference.PullLink(prInput) is { } qualified)
        {
            return SindriErrors.SkillPrInputInvalid.With($"the PR is in {PrReference.OwnerRepoOf(qualified)}, which does not match a verified checkout origin (fix: check the workflow repo and its configured origin)");
        }

        if (link is null || pulls is null)
        {
            return Results.Success<string?>(value: null);
        }

        var view = await pulls.Get(link, cancellationToken).ConfigureAwait(false);
        return Results.Success(view.IsSuccess && IsSameRepoPushTarget(link, view.Value) ? view.Value.HeadRef : null);
    }

    private async ValueTask<string?> ResolveLink(string repoPath, string prInput, CancellationToken cancellationToken)
    {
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
