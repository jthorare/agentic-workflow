using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The open pull request of a branch, looked up in the repo's list of open ones (issue 6750). Only one whose head is that branch in that repo counts, so a fork's never does. A repo that is in no checkout of the
/// profile, or for which Sindri has no forge, has none. The default branch and the shared ones never have one: their pull request is a release, not a card's work.
/// </summary>
/// <param name="repos">The 'owner/name' of each profile repo.</param>
/// <param name="forges">The forge repository of a checkout.</param>
/// <param name="pulls">The forge.</param>
/// <param name="time">Says how old a pull request is.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BranchPulls(BoardRepos repos, IForgeRepos forges, IPullRequests pulls, TimeProvider time)
{
    // why beside the forge's default branch: the port does not say which branches are protected
    internal static IReadOnlyList<string> Shared { get; } = ["main", "master", "develop"];

    // why: an update of Sindri finds the pull requests of old cards too, and must not move them or start a column's workflow
    private static readonly TimeSpan _moves = TimeSpan.FromHours(24);

    /// <summary>Finds the branch's open pull request in the repo's list, which is read once a pass.</summary>
    /// <param name="branch">The branch.</param>
    /// <param name="read">What the pass has read so far, by repo.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>The pull request, a success with null when there is none, or the forge's error.</returns>
    internal async ValueTask<Result<CardPull?>> Of(CardBranch branch, Dictionary<string, Result<RepoHeads?>> read, CancellationToken cancellationToken)
    {
        var listed = await Listed(branch.Repo, read, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        return Results.Success(listed.Value is { } repo ? Among(repo, branch) : null);
    }

    /// <summary>The pull request a card already shows, when the repo's list still has it open.</summary>
    /// <param name="pr">The card's pull request, 'owner/name#number'.</param>
    /// <param name="from">Who linked it.</param>
    /// <param name="read">What the pass has read so far, by repo.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>The pull request, a success with null when it is closed or unknown, or the forge's error.</returns>
    internal async ValueTask<Result<CardPull?>> Shown(string pr, string from, Dictionary<string, Result<RepoHeads?>> read, CancellationToken cancellationToken)
    {
        if (!BoardPr.TryParse(pr, out var slug, out var number))
        {
            return Results.Success<CardPull?>(value: null);
        }

        var listed = await Listed(slug, read, cancellationToken).ConfigureAwait(false);
        return listed.IsError
            ? listed.Error
            : Results.Success(listed.Value?.Heads.FirstOrDefault(h => h.Number == number) is { } head ? Pull(pr, head, from) : null);
    }

    /// <summary>The repo's open pull requests, read once a pass; a success with null for a repo Sindri has no forge for.</summary>
    internal async ValueTask<Result<RepoHeads?>> Listed(string slug, Dictionary<string, Result<RepoHeads?>> read, CancellationToken cancellationToken)
    {
        if (!read.TryGetValue(slug, out var listed))
        {
            listed = await Read(slug, cancellationToken).ConfigureAwait(false);
            read[slug] = listed;
        }

        return listed;
    }

    private CardPull Pull(string pr, OpenHead head, string from) =>
        new(pr, head.Draft, from) { Old = head.OpenedAt is not { } at || time.GetUtcNow() - at > _moves };

    private CardPull? Among(RepoHeads repo, CardBranch branch)
    {
        if (Shared.Contains(branch.Branch, StringComparer.Ordinal) || string.Equals(branch.Branch, repo.Usual, StringComparison.Ordinal))
        {
            return null;
        }

        var head = repo.Heads.FirstOrDefault(h => WorktreeTrackingRules.IsBranchHead(repo.Repo, h.HeadRepo, h.HeadRef, branch.Repo, branch.Branch));
        return head is null
            ? null
            : Pull(BoardPr.Format(repo.Repo, head.Number), head, CardPull.OfBranch + branch.Branch);
    }

    private async ValueTask<Result<RepoHeads?>> Read(string slug, CancellationToken cancellationToken)
    {
        var none = Results.Success<RepoHeads?>(value: null);
        var profile = await repos.Read(cancellationToken).ConfigureAwait(false);
        if (profile.IsError)
        {
            return profile.Error;
        }

        if (profile.Value.FirstOrDefault(r => string.Equals(r.Repo, slug, StringComparison.OrdinalIgnoreCase)).Checkout is not { } checkout)
        {
            return none;
        }

        var forge = await forges.OfWorkspace(checkout.Path, cancellationToken).ConfigureAwait(false);
        if (forge.IsError)
        {
            return Unusable(forge.Error) ? none : forge.Error;
        }

        var listed = await List(forge.Value, cancellationToken).ConfigureAwait(false);
        return listed.IsError && Unusable(listed.Error) ? none : listed;
    }

    private async ValueTask<Result<RepoHeads?>> List(PullRepo forge, CancellationToken cancellationToken)
    {
        var repo = forge.Owner + "/" + forge.Name;
        var heads = await pulls.OpenHeads(forge, cancellationToken).ConfigureAwait(false);
        if (heads.IsError || heads.Value.Count == 0)
        {
            return heads.IsError ? heads.Error : new RepoHeads(repo, Usual: null, heads.Value, forge.Host);
        }

        var usual = await pulls.DefaultBranch(forge, cancellationToken).ConfigureAwait(false);
        return usual.IsError ? usual.Error : new RepoHeads(repo, usual.Value, heads.Value, forge.Host);
    }

    // no forge configured, or one that turns this repo away: not a fault of the sweep, and it would repeat every five minutes
    private static bool Unusable(Error error) =>
        string.Equals(error.Code, SindriErrors.NoForge.Code, StringComparison.Ordinal) || string.Equals(error.Code, SindriErrors.ForgeRefused.Code, StringComparison.Ordinal);
}
