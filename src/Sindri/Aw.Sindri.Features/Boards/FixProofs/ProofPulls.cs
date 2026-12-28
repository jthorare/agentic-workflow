using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>The commits of a card's pull request, as the forge or Sindri's stored records say them.</summary>
/// <param name="forges">The forge repository of a checkout.</param>
/// <param name="pulls">The forge.</param>
/// <param name="facts">The stored records of open pull requests.</param>
/// <param name="closed">The stored records of closed ones.</param>
internal sealed class ProofPulls(IForgeRepos forges, IPullRequests pulls, IReviewFacts facts, IOpenPrIndex closed)
{
    /// <summary>Asks the forge for the commits to compare.</summary>
    /// <param name="repoPath">The repo's main checkout.</param>
    /// <param name="pr">The card's pull request, or null.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>The head of the pull request (null without one) and the newest commit of the branch it goes into, or of the usual branch without one.</returns>
    internal async ValueTask<Result<(string? Head, string Base)>> Now(string repoPath, string? pr, CancellationToken cancellationToken)
    {
        var repo = await forges.OfWorkspace(repoPath, cancellationToken).ConfigureAwait(false);
        if (repo.IsError)
        {
            return repo.Error;
        }

        if (!BoardPr.TryParse(pr, out var slug, out var number))
        {
            var usual = await pulls.DefaultBranch(repo.Value, cancellationToken).ConfigureAwait(false);
            return usual.IsError ? usual.Error : (await pulls.BranchHead(repo.Value, usual.Value, cancellationToken).ConfigureAwait(false)).Map(static tip => ((string?)null, tip));
        }

        var pull = await pulls.Get(string.Create(CultureInfo.InvariantCulture, $"https://{repo.Value.Host}/{slug}/pull/{number}"), cancellationToken).ConfigureAwait(false);
        if (pull.IsError)
        {
            return pull.Error;
        }

        return pull.Value.BaseSha is { } tip
            ? ((string?)pull.Value.HeadSha, tip)
            : (await pulls.BranchHead(repo.Value, pull.Value.Base, cancellationToken).ConfigureAwait(false)).Map(found => ((string?)pull.Value.HeadSha, found));
    }

    /// <summary>The pull request's head as stored; no call goes to the forge.</summary>
    /// <param name="pr">The pull request.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The head and when the record last changed (null for a merged one), or null when no record says it.</returns>
    internal async ValueTask<(string Head, DateTimeOffset? At)?> Stored(string pr, CancellationToken cancellationToken)
    {
        var open = await facts.OpenPulls(cancellationToken).ConfigureAwait(false);
        if (open.IsSuccess && open.Value.FirstOrDefault(p => string.Equals(BoardPr.Format(p.Repo, p.Number), pr, StringComparison.OrdinalIgnoreCase)) is { HeadSha: { } head } pull)
        {
            return (head, pull.UpdatedAt);
        }

        var gone = await closed.Closed([pr], cancellationToken).ConfigureAwait(false);
        return gone.IsSuccess && gone.Value?.GetValueOrDefault(pr)?.HeadSha is { } last ? (last, null) : null;
    }
}
