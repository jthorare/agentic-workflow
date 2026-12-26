using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.PrCheckout;

/// <summary>Finds the profile's checkout of a pull request's repository and brings the newest head into it (issue 6774, F7).</summary>
/// <param name="cards">Names the pull request of the run's card when none is named.</param>
/// <param name="scrubber">Redacts the title and the description.</param>
/// <param name="approved">The live profile: the checkouts.</param>
/// <param name="forges">Names the repository of a checkout.</param>
/// <param name="pulls">Reads the pull request.</param>
/// <param name="heads">Fetches.</param>
internal sealed class PullCheckoutPort(IApprovedProfile approved, IForgeRepos forges, IPullRequests pulls, IPrHead heads, ICardPullNames cards, ITextScrubber scrubber) : IPullCheckoutPort
{
    private const int MaxFiles = 300;
    private const int MaxTitle = 200;
    private const int MaxText = 4000;

    public async ValueTask<Result<PullCheckout>> Fetch(string? pull, WorkflowRunId run, CancellationToken cancellationToken)
    {
        var named = pull is null ? await OfCard(run, cancellationToken).ConfigureAwait(false) : Results.Success(pull);
        if (named.IsError)
        {
            return named.Error;
        }

        var view = await pulls.Get(named.Value, cancellationToken).ConfigureAwait(false);
        if (view.IsError)
        {
            return view.Error;
        }

        var latest = await approved.Latest(cancellationToken).ConfigureAwait(false);
        if (latest.IsError)
        {
            return latest.Error;
        }

        // why: the link is the forge port's own, 'https://<host>/<owner>/<name>/pull/<number>'
        var link = new Uri(view.Value.Link);
        var parts = link.AbsolutePath.Trim('/').Split('/');
        var target = new PullRepo(link.Host, parts[0], parts[1]);
        foreach (var repo in latest.Value?.Profile.Repos ?? [])
        {
            var origin = await forges.OfWorkspace(repo.Path, cancellationToken).ConfigureAwait(false);
            if (origin.IsError || !Same(origin.Value, target))
            {
                continue;
            }

            var fetched = await heads.Fetch(repo.Path, int.Parse(parts[^1], CultureInfo.InvariantCulture), view.Value.HeadSha, view.Value.Base, cancellationToken).ConfigureAwait(false);
            return fetched.IsError ? fetched.Error : Found(view.Value, repo.Name, fetched.Value);
        }

        return SindriErrors.GraphBlockFailed.With($"no repo of the profile is the checkout of {target.Owner}/{target.Name} (fix: add it with 'sindri repo add <path>')");
    }

    private async ValueTask<Result<string>> OfCard(WorkflowRunId run, CancellationToken cancellationToken)
    {
        var listed = await cards.Of(run, cancellationToken).ConfigureAwait(false);
        return listed.IsError ? listed.Error
            : listed.Value.Count == 1 ? Results.Success(PrWaitBlock.LinkOf(listed.Value[0]))
            : SindriErrors.GraphBlockFailed.With(listed.Value.Count == 0
                ? "name the pull request in 'pull': this run has no card, or its card has none"
                : $"name one pull request in 'pull': the card has {string.Join(", ", listed.Value)}");
    }

    private PullCheckout Found(PullView view, string repo, IReadOnlyList<string> files) =>
        new(view.Link, repo, view.HeadSha, view.Base, Short(view.Title, MaxTitle), Short(view.Body ?? string.Empty, MaxText), [.. files.Take(MaxFiles)], Math.Max(0, files.Count - MaxFiles));

    private string Short(string text, int most)
    {
        var clean = scrubber.Scrub(text);
        return clean.Length > most ? clean[..most] + "..." : clean;
    }

    private static bool Same(PullRepo a, PullRepo b) =>
        string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Owner, b.Owner, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
}
