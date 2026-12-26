using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.PrCheckout;

/// <summary>Finds the profile's checkout of a pull request's repository and brings the newest head into it (issue 6774, F7).</summary>
/// <param name="approved">The live profile: the checkouts.</param>
/// <param name="forges">Names the repository of a checkout.</param>
/// <param name="pulls">Reads the pull request.</param>
/// <param name="heads">Fetches.</param>
internal sealed class PullCheckoutPort(IApprovedProfile approved, IForgeRepos forges, IPullRequests pulls, IPrHead heads) : IPullCheckoutPort
{
    public async ValueTask<Result<PullCheckout>> Fetch(string pull, CancellationToken cancellationToken)
    {
        var view = await pulls.Get(pull, cancellationToken).ConfigureAwait(false);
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
            return fetched.IsError ? fetched.Error : new PullCheckout(view.Value.Link, repo.Name, view.Value.HeadSha, view.Value.Base);
        }

        return SindriErrors.GraphBlockFailed.With($"no repo of the profile is the checkout of {target.Owner}/{target.Name} (fix: add it with 'sindri repo add <path>')");
    }

    private static bool Same(PullRepo a, PullRepo b) =>
        string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Owner, b.Owner, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
}
