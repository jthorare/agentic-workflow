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
        var at = await Find(pull, run, cancellationToken).ConfigureAwait(false);
        if (at.IsError)
        {
            return at.Error;
        }

        var (view, repo) = at.Value;
        var number = int.Parse(view.Link[(view.Link.LastIndexOf('/') + 1)..], CultureInfo.InvariantCulture);
        var fetched = await heads.Fetch(repo.Path, number, view.HeadSha, view.Base, cancellationToken).ConfigureAwait(false);
        return fetched.IsError ? fetched.Error : Found(view, repo.Name, fetched.Value);
    }

    public async ValueTask<Result<PullCheckout>> Look(string? pull, WorkflowRunId run, CancellationToken cancellationToken)
    {
        var at = await Find(pull, run, cancellationToken).ConfigureAwait(false);
        return at.IsError ? at.Error : Found(at.Value.View, at.Value.Repo.Name, []);
    }

    // the pull request and the profile's checkout of its repository; reads only
    private async ValueTask<Result<(PullView View, RepoEntry Repo)>> Find(string? pull, WorkflowRunId run, CancellationToken cancellationToken)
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
        return await Holder(latest.Value?.Profile, target, cancellationToken).ConfigureAwait(false) is { } repo
            ? (view.Value, repo)
            : SindriErrors.GraphBlockFailed.With($"no repo of the profile is the checkout of {target.Owner}/{target.Name} (fix: add it with 'sindri repo add <path>')");
    }

    private async ValueTask<RepoEntry?> Holder(SindriProfile? profile, PullRepo target, CancellationToken cancellationToken)
    {
        foreach (var repo in profile?.Repos ?? [])
        {
            var origin = await forges.OfWorkspace(repo.Path, cancellationToken).ConfigureAwait(false);
            if (origin.IsSuccess && Same(origin.Value, target))
            {
                return repo;
            }
        }

        return null;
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

    private PullCheckout Found(PullView view, string repo, IReadOnlyList<PrFile> files)
    {
        var (title, text) = (Short(view.Title, MaxTitle), Short(view.Body ?? string.Empty, MaxText));
        // why twice for the paths: each may be in 'files' and again in 'unread'. A path past the room is counted as unlisted
        var room = PrDiff.OutputRoom - PrDiff.Stored(title) - PrDiff.Stored(text);
        List<PrFile> listed = [.. files.Take(MaxFiles).TakeWhile(f => (room -= 2 * (PrDiff.Stored(f.Path) + 1)) >= 0)];
        room = Math.Max(0, room);
        // why before the cut to size: redacting can change a length; a file that can't fit is left out whole and is not worth scrubbing
        var (diff, unread, size) = PrDiff.Fit([.. listed.Select(f => f.Diff.Length > room ? f : Scrubbed(f))], room);
        return new(view.Link, repo, view.HeadSha, view.Base, title, text, [.. listed.Select(static f => f.Path)], files.Count - listed.Count, diff, unread, size, room);
    }

    // why: the redaction can take out whole lines (a key block, or all of it when a rule runs out of time); code could hide there, so such a file is not read
    private PrFile Scrubbed(PrFile file)
    {
        var clean = scrubber.Scrub(file.Diff);
        return file with { Diff = clean.AsSpan().Count('\n') == file.Diff.AsSpan().Count('\n') ? clean : string.Empty };
    }

    private string Short(string text, int most)
    {
        var clean = scrubber.Scrub(text);
        return clean.Length > most ? clean[..most] + "..." : clean;
    }

    private static bool Same(PullRepo a, PullRepo b) =>
        string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Owner, b.Owner, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
}
