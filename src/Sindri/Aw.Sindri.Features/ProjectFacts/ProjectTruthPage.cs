using Aw.Sindri.Core.Projects.Cards;
using Aw.Sindri.Core.Projects.TruthSources;

namespace Aw.Sindri.Features.ProjectFacts;

/// <summary>Puts each card's truth on the page: ONE facts read for the union of every card's sources, then the pure build per card in memory.</summary>
internal static class ProjectTruthPage
{
    /// <summary>The row the page carries when PRs are in scope but no GitHub login is known, so no PR can show as blocked on the owner (issue 3797). An unset setting is no failure, so the state is Ok: the hint shows on the freshness line and the line is not tinted (issue 4066).</summary>
    internal static readonly ProjectFreshnessRow NoLogin = new("github-login", ProjectFreshnessState.Ok, "not known: connect GitHub or set review.login to see what is blocked on you", At: null);

    /// <summary>Attaches the truth to every card of the page.</summary>
    /// <param name="page">The page built from the owner state and Linear's facts.</param>
    /// <param name="profileRepos">The repos 'review.projects' names, by project key.</param>
    /// <param name="facts">The facts port; read once.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <param name="now">The page's clock reading, for how long a red PR has been red; null leaves the age out.</param>
    /// <returns>The page with each card's <see cref="ProjectCard.Truth"/> set, plus <see cref="NoLogin"/> when PRs are in scope and no login is known; the page with one failing freshness row when the facts read failed.</returns>
    internal static async ValueTask<ProjectsPage> Attach(ProjectsPage page, IReadOnlyDictionary<string, IReadOnlyList<string>> profileRepos, IProjectTruthFacts facts, CancellationToken cancellationToken, DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(profileRepos);
        ArgumentNullException.ThrowIfNull(facts);
        var cards = page.Projects.Concat(page.Finished).Concat(page.Hidden).ToList();
        var sources = cards.ToDictionary(
            static c => c.Key,
            c => ProjectTruths.SourcesOf([.. c.Links.Select(static l => l.Url), .. c.LinearPullUrls],
                c.Repos, profileRepos.GetValueOrDefault(c.Key) ?? [], c.Branches, c.Items),
            StringComparer.Ordinal);
        var union = Union(sources.Values);
        if (IsEmpty(union))
        {
            return page;
        }

        var read = await facts.Read(union, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            var line = read.Error.Message.Split('\n', 2)[0].Trim();
            return page with { Freshness = [.. page.Freshness, new ProjectFreshnessRow("sindri", ProjectFreshnessState.Failing, line, At: null)] };
        }

        ProjectCard With(ProjectCard card) => card with { Truth = ProjectTruths.Build(new ProjectTruthInputs(sources[card.Key], read.Value, now)) };
        return page with { Projects = [.. page.Projects.Select(With)], Finished = [.. page.Finished.Select(With)], Hidden = [.. page.Hidden.Select(With)], Freshness = read.Value.Owner is null && read.Value.Pulls.Count > 0 ? [.. page.Freshness, NoLogin] : page.Freshness };
    }

    private static bool IsEmpty(ProjectSources sources) =>
        sources.Repos.Count == 0 && sources.LinearRepos.Count == 0 && sources.PullUrls.Count == 0 && sources.Items is null or { Count: 0 };

    // why: a branch source reads its repo's PRs; each project then keeps only its own branch's PRs (#4333); a typed item id is read from the items view (#4499)
    private static ProjectSources Union(IEnumerable<ProjectSources> all)
    {
        var list = all.ToList();
        return new ProjectSources(
            [.. list.SelectMany(static s => s.Repos.Concat((s.Branches ?? []).Select(static b => b.Repo))).Distinct(StringComparer.OrdinalIgnoreCase)],
            [.. list.SelectMany(static s => s.PullUrls).Distinct(StringComparer.OrdinalIgnoreCase)],
            Branches: null,
            Items: [.. list.SelectMany(static s => s.Items ?? []).Distinct(StringComparer.Ordinal)])
        {
            LinearRepos = [.. list.SelectMany(static s => s.LinearRepos).Distinct(StringComparer.OrdinalIgnoreCase)],
        };
    }
}
