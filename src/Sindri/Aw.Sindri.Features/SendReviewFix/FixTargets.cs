using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.SendReviewFix;

/// <summary>
/// Checks the PR a fix task names (PR review page spec §8.2, §9): <see cref="ReviewPullLinks"/> finds it, and the forge names its head branch and repository (when it doesn't,
/// the task is still made and posted, with "branch: unknown", and has no task file).
/// </summary>
/// <param name="links">Finds the pull request.</param>
/// <param name="pulls">The forge port: the PR's head and the credential's own login.</param>
/// <param name="logger">Where an unnamed head is reported.</param>
internal sealed partial class FixTargets(ReviewPullLinks links, IPullRequests pulls, ILogger<FixTargets> logger)
{
    /// <summary>Resolves the PR.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The target, or the refusal.</returns>
    internal async ValueTask<Result<FixTarget>> Resolve(SendReviewFixRequest request, CancellationToken cancellationToken)
    {
        var found = await links.Find(request.Owner, request.Repo, request.Number, cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : await Pull(request, found.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<FixTarget>> Pull(SendReviewFixRequest request, ReviewPullFound found, CancellationToken cancellationToken)
    {
        var view = await pulls.Get(found.Link, cancellationToken).ConfigureAwait(false);
        if (view.IsError)
        {
            return view.Error.Code == SindriErrors.ForgeNotFound.Code ? ReviewPullLinks.NotFound(found.Slug, request.Number) : view.Error;
        }

        var known = view.Value is { HeadRef.Length: > 0, HeadRepo.Length: > 0 };
        if (!known)
        {
            LogHeadUnknown(logger, found.Slug, request.Number);
        }

        var posts = await PostsThread(found.Author, found.Login, cancellationToken).ConfigureAwait(false);
        return new FixTarget(found.Slug, found.Link, known ? view.Value.HeadRepo : null, known ? view.Value.HeadRef : null, posts, RepoOf(found.Profile, request.Repo));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The forge names no head branch or repository for {Repo}#{Number}; the fix task has no task file and goes to a babysitter or waits")]
    private static partial void LogHeadUnknown(ILogger logger, string repo, int number);

    // why: a thread is Sindri's note on the owner's own PR or an agent's (the forge credential's login); on a contributor's PR the task is the item only
    private async ValueTask<bool> PostsThread(string author, string login, CancellationToken cancellationToken)
    {
        if (string.Equals(author, login, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var self = await pulls.Self(cancellationToken).ConfigureAwait(false);
        return self.IsSuccess && string.Equals(author, self.Value, StringComparison.OrdinalIgnoreCase);
    }

    // why: the item belongs to the profile repo the PR's repo names; no match leaves it to the caller's own repo
    private static RepoName? RepoOf(SindriProfile profile, string name) =>
        profile.Repos?.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)) is { } entry && RepoName.TryFrom(entry.Name, out var repo) ? repo : null;
}
