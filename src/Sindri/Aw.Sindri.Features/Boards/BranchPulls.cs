using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The open pull request of a branch, asked of the forge (issue 6750). Only one whose head is that branch in that repo counts, so a fork's never does. A repo that is in no checkout of the
/// profile, or whose forge Sindri can't use, has none.
/// </summary>
/// <param name="repos">The 'owner/name' of each profile repo.</param>
/// <param name="forges">The forge repository of a checkout.</param>
/// <param name="pulls">The forge.</param>
/// <param name="time">Says how old a pull request is.</param>
internal sealed class BranchPulls(BoardRepos repos, IForgeRepos forges, IPullRequests pulls, TimeProvider time)
{
    // why: an update of Sindri finds the pull requests of old cards too, and must not move them or start a column's workflow
    private static readonly TimeSpan _moves = TimeSpan.FromHours(24);

    /// <summary>Finds the branch's open pull request.</summary>
    /// <param name="branch">The branch.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>The pull request, a success with null when there is none, or the forge's error.</returns>
    internal async ValueTask<Result<CardPull?>> Of(CardBranch branch, CancellationToken cancellationToken)
    {
        var none = Results.Success<CardPull?>(value: null);
        var profile = await repos.Read(cancellationToken).ConfigureAwait(false);
        if (profile.IsError)
        {
            return profile.Error;
        }

        if (profile.Value.FirstOrDefault(r => string.Equals(r.Repo, branch.Repo, StringComparison.OrdinalIgnoreCase)).Checkout is not { } checkout)
        {
            return none;
        }

        var forge = await forges.OfWorkspace(checkout.Path, cancellationToken).ConfigureAwait(false);
        if (forge.IsError)
        {
            return Unusable(forge.Error) ? none : forge.Error;
        }

        var found = await Open(forge.Value, branch, cancellationToken).ConfigureAwait(false);
        return found.IsError && Unusable(found.Error) ? none : found;
    }

    private async ValueTask<Result<CardPull?>> Open(PullRepo forge, CardBranch branch, CancellationToken cancellationToken)
    {
        var found = await pulls.Find(new FindPull(forge, branch.Branch, Marker: null), cancellationToken).ConfigureAwait(false);
        if (found.IsError || found.Value is not { } open)
        {
            return found.IsError ? found.Error : Results.Success<CardPull?>(value: null);
        }

        var view = await pulls.Get(open.Link, cancellationToken).ConfigureAwait(false);
        if (view.IsError)
        {
            return view.Error;
        }

        var repo = forge.Owner + "/" + forge.Name;
        return view.Value.State == PullState.Open && WorktreeTrackingRules.IsBranchHead(repo, view.Value.HeadRepo, view.Value.HeadRef, branch.Repo, branch.Branch)
            ? new CardPull(BoardPr.Format(repo, open.Number), view.Value.Draft, CardPull.OfBranch + branch.Branch) { Old = view.Value.OpenedAt is not { } at || time.GetUtcNow() - at > _moves }
            : Results.Success<CardPull?>(value: null);
    }

    // no forge configured, or one that turns this repo away: not a fault of the sweep, and it would repeat every five minutes
    private static bool Unusable(Error error) =>
        string.Equals(error.Code, SindriErrors.NoForge.Code, StringComparison.Ordinal) || string.Equals(error.Code, SindriErrors.ForgeRefused.Code, StringComparison.Ordinal);
}
