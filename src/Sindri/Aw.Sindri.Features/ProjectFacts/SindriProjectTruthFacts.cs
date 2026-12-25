using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Items.Vocabulary;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.TruthSources;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.ProjectFacts;

/// <summary>
/// <see cref="IProjectTruthFacts"/> over Sindri's own data, one read for the whole page: the stored open PR records (<see cref="IReviewFacts"/>), one batched read of the stored CI summaries for the
/// heads in scope (<see cref="IReviewSummaries.ReadMany"/>, no forge call), the 'items' and 'item-links' views and the collector's live sessions. Each running session's profile repo is resolved to its
/// checkout's "owner/name" origin (<see cref="IRepoScanTree"/>) so two repos with the same short name never collide. The owner's GitHub login is read once per page the way the Reviews read reads it
/// (<see cref="ReviewConnectRules"/>): the profile's 'review.login', else the GitHub connection's login, and none while the connection needs connecting.
/// </summary>
/// <param name="reviews">The open PR records.</param>
/// <param name="summaries">The per-head CI summaries.</param>
/// <param name="views">The 'items' and 'item-links' views.</param>
/// <param name="sessions">The collector's snapshot.</param>
/// <param name="approvals">The approved profile, for 'review.login' and the repo checkouts.</param>
/// <param name="account">The GitHub connection.</param>
/// <param name="tree">Reads each profile checkout's git origin to match sessions by owner/name.</param>
internal sealed class SindriProjectTruthFacts(IReviewFacts reviews, IReviewSummaries summaries, IViewReader views, ISessionSnapshot sessions, IApprovedProfile approvals, IGitHubAccount account, IRepoScanTree tree) : IProjectTruthFacts
{
    public async ValueTask<Result<ProjectTruthFacts>> Read(ProjectSources union, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(union);
        var read = await reviews.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        List<ReviewPull> inScope = [.. read.Value.Pulls.Where(p => InScope(p, union))];
        var found = await ReadSummaries(inScope, cancellationToken).ConfigureAwait(false);
        var items = await Items(union, cancellationToken).ConfigureAwait(false);
        if (items.IsError)
        {
            return items.Error;
        }

        var profile = await ReadProfile(inScope.Count > 0 || HasSessions(), cancellationToken).ConfigureAwait(false);
        var agents = await Agents(profile, cancellationToken).ConfigureAwait(false);
        var owner = inScope.Count == 0 ? null : await Owner(profile, read.Value.Github?.LastCode, cancellationToken).ConfigureAwait(false);
        return new ProjectTruthFacts(inScope, found, items.Value, agents, owner);
    }

    private bool HasSessions() => sessions.Current is { Sessions.Count: > 0 };

    private static bool InScope(ReviewPull pull, ProjectSources union) =>
        union.Repos.Contains(pull.Repo, StringComparer.OrdinalIgnoreCase)
        || (pull.Url is { } url && union.PullUrls.Contains(url.TrimEnd('/'), StringComparer.OrdinalIgnoreCase));

    private async ValueTask<Dictionary<string, ReviewSummary>> ReadSummaries(List<ReviewPull> inScope, CancellationToken cancellationToken)
    {
        var heads = new Dictionary<ReviewPullRef, string>();
        foreach (var pull in inScope)
        {
            if (pull.HeadSha is { } sha && ReviewPullRef.TryParse(pull.Repo, pull.Number) is { } reference)
            {
                heads[reference] = sha;
            }
        }

        var found = new Dictionary<string, ReviewSummary>(StringComparer.Ordinal);
        if (heads.Count == 0)
        {
            return found;
        }

        var batch = await summaries.ReadMany(heads, cancellationToken).ConfigureAwait(false);
        if (batch.IsSuccess)
        {
            foreach (var (reference, summary) in batch.Value)
            {
                found[string.Create(CultureInfo.InvariantCulture, $"{reference.Owner}/{reference.Repo}#{reference.Number}")] = summary;
            }
        }

        return found;
    }

    private async ValueTask<SindriProfile?> ReadProfile(bool needed, CancellationToken cancellationToken)
    {
        if (!needed)
        {
            return null;
        }

        var approved = await approvals.ForRead(cancellationToken).ConfigureAwait(false);
        return approved.IsError ? null : approved.Value?.Profile;
    }

    // why: a login Sindri can't read only turns "blocked on you" off (the page says why); it never fails the truth read
    private async ValueTask<string?> Owner(SindriProfile? profile, string? lastCode, CancellationToken cancellationToken)
    {
        var current = await account.Current(cancellationToken).ConfigureAwait(false);
        if (current.IsError || ReviewConnectRules.For(current.Value, ReviewConnectRules.HasProfileToken(profile?.Context), lastCode) is not null)
        {
            return null;
        }

        var typed = profile?.Review?.Login;
        var login = string.IsNullOrWhiteSpace(typed) ? current.Value.Login : typed;
        return string.IsNullOrWhiteSpace(login) ? null : login;
    }

    private async ValueTask<Result<IReadOnlyList<ProjectTruthItem>>> Items(ProjectSources union, CancellationToken cancellationToken)
    {
        var rows = await views.List<ItemRow>(ViewNames.Items, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var links = await views.List<ItemLinkRow>(ViewNames.ItemLinks, cancellationToken).ConfigureAwait(false);
        if (links.IsError)
        {
            return links.Error;
        }

        var byItem = links.Value.Where(static l => l.Kind == ItemLinkKind.Pr && l.Url is not null).ToLookup(static l => l.Item, static l => l.Url ?? string.Empty);
        IReadOnlyList<ProjectTruthItem> items = [.. rows.Value
            .Where(static r => r.State != ItemState.Cancelled)
            .Select(r => new ProjectTruthItem(r.Repo?.Value, r.State == ItemState.Done, [.. byItem[r.Id]], r.Id))
            .Where(i => Wanted(i, union))];
        return Results.Success(items);
    }

    // a PR-linked item, or one a project names by id (#4499)
    private static bool Wanted(ProjectTruthItem item, ProjectSources union) =>
        item.LinkUrls.Count > 0 || (item.Item is { } id && (union.Items?.Contains(id.Value, StringComparer.Ordinal) ?? false));

    private async ValueTask<IReadOnlyList<ProjectTruthAgent>> Agents(SindriProfile? profile, CancellationToken cancellationToken)
    {
        if (sessions.Current is not { Sessions.Count: > 0 } current)
        {
            return [];
        }

        var slugs = await RepoSlugs(profile, current.Sessions, cancellationToken).ConfigureAwait(false);
        return [.. current.Sessions.Select(s => new ProjectTruthAgent(
            s.Repo is { } repo && slugs.TryGetValue(repo.Value, out var slug) ? slug : null,
            s.State is SessionState.Running or SessionState.Asking))];
    }

    private async ValueTask<Dictionary<string, string>> RepoSlugs(SindriProfile? profile, IReadOnlyList<ObservedSession> live, CancellationToken cancellationToken)
    {
        var needed = NeededRepos(live);
        var slugs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (needed.Count == 0)
        {
            return slugs;
        }

        foreach (var checkout in profile?.Repos ?? [])
        {
            if (needed.Contains(checkout.Name) && RepoScanRules.Origin(await tree.Origin(checkout.Path, cancellationToken).ConfigureAwait(false))?.Slug is { } slug)
            {
                slugs[checkout.Name] = slug;
            }
        }

        return slugs;
    }

    private static HashSet<string> NeededRepos(IReadOnlyList<ObservedSession> live)
    {
        var needed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var session in live)
        {
            if (session.State is SessionState.Running or SessionState.Asking && session.Repo is { } repo)
            {
                _ = needed.Add(repo.Value);
            }
        }

        return needed;
    }
}
