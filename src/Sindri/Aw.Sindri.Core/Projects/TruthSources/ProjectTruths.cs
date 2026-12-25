using System.Globalization;
using Aw.Sindri.Core.Health;
using Aw.Sindri.Core.Projects.Sources;
using Aw.Sindri.Core.Projects.Truth;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Core.Projects.TruthSources;

/// <summary>Derives a project's truth from Sindri's own data (issue 3718), pure.</summary>
public static class ProjectTruths
{
    /// <summary>A project's sources: its link urls that name a GitHub PR or repo, its Linear repos and the profile's 'review.projects[].repos' for it.</summary>
    /// <param name="linkUrls">The urls of the card's links.</param>
    /// <param name="linearRepos">The Linear card's repos.</param>
    /// <param name="profileRepos">The repos 'review.projects' names for this project.</param>
    /// <returns>The sources, each list without duplicates.</returns>
    public static ProjectSources SourcesOf(IReadOnlyList<string> linkUrls, IReadOnlyList<string> linearRepos, IReadOnlyList<string> profileRepos)
    {
        ArgumentNullException.ThrowIfNull(linkUrls);
        ArgumentNullException.ThrowIfNull(linearRepos);
        ArgumentNullException.ThrowIfNull(profileRepos);
        var repos = new List<string>();
        var pulls = new List<string>();
        var branches = new List<BranchSource>();
        foreach (var link in linkUrls)
        {
            if (BranchSource.FromLink(link) is { } branch)
            {
                branches.Add(branch);
                continue;
            }

            switch (GithubLink(link))
            {
                case (_, true):
                    pulls.Add(link.TrimEnd('/'));
                    break;
                case (var repo, false):
                    repos.Add(repo);
                    break;
                default:
                    break;
            }
        }

        repos.AddRange(linearRepos);
        repos.AddRange(profileRepos);
        return new ProjectSources([.. repos.Distinct(StringComparer.OrdinalIgnoreCase)], [.. pulls.Distinct(StringComparer.OrdinalIgnoreCase)], [.. branches.Distinct()]);
    }

    // a PR counts for a project that names its head branch, or a prefix of it, in the PR's repo
    // #4499: a prefix means the whole name or a '/' boundary after it, so "feat" and "feat/" both take "feat" and "feat/x" and neither takes "feature-x"
    private static bool OnPrefix(string head, string prefix)
    {
        var stem = prefix.TrimEnd('/');
        return string.Equals(head, stem, StringComparison.Ordinal) || head.StartsWith(stem + "/", StringComparison.Ordinal);
    }

    private static bool OnNamedBranch(ProjectSources sources, ReviewPull pull) =>
        pull.HeadRef is { } head && (sources.Branches ?? []).Any(b => string.Equals(b.Repo, pull.Repo, StringComparison.OrdinalIgnoreCase) && (b.IsPrefix ? OnPrefix(head, b.Name) : string.Equals(head, b.Name, StringComparison.Ordinal)));

    /// <summary>The sources of <see cref="SourcesOf(IReadOnlyList{string}, IReadOnlyList{string}, IReadOnlyList{string})"/> plus the project's typed branches and work-item ids (#4499).</summary>
    /// <param name="linkUrls">The urls of the card's links.</param>
    /// <param name="linearRepos">The Linear card's repos.</param>
    /// <param name="profileRepos">The repos 'review.projects' names for this project.</param>
    /// <param name="typedBranches">The typed branch and branch-prefix sources, or null.</param>
    /// <param name="typedItems">The typed work-item ids, or null.</param>
    /// <returns>The sources, each list without duplicates.</returns>
    public static ProjectSources SourcesOf(IReadOnlyList<string> linkUrls, IReadOnlyList<string> linearRepos, IReadOnlyList<string> profileRepos, IReadOnlyList<BranchSource>? typedBranches, IReadOnlyList<string>? typedItems)
    {
        var linked = SourcesOf(linkUrls, linearRepos, profileRepos);
        return linked with
        {
            Branches = [.. (linked.Branches ?? []).Concat(typedBranches ?? []).Distinct()],
            Items = typedItems is { Count: > 0 } ? [.. typedItems.Distinct(StringComparer.Ordinal)] : null,
        };
    }

    // "https://github.com/o/n/pull/N" is a PR of o/n, "https://github.com/o/n" is the repo; anything else is no source
    private static (string Repo, bool IsPull)? GithubLink(string url)
    {
        const string Prefix = "https://github.com/";
        if (!url.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var parts = url[Prefix.Length..].TrimEnd('/').Split('/');
        return parts switch
        {
            [{ Length: > 0 } owner, { Length: > 0 } name] => (owner + "/" + (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name), false),
            [{ Length: > 0 } owner, { Length: > 0 } name, "pull", var number] when number.All(char.IsAsciiDigit) && number.Length > 0 => (owner + "/" + name, true),
            _ => null,
        };
    }

    /// <summary>Builds the truth of one project.</summary>
    /// <param name="inputs">What it reads.</param>
    /// <returns>The truth.</returns>
    public static ProjectTruth Build(ProjectTruthInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var (sources, facts) = (inputs.Sources, inputs.Facts);
        var named = sources.PullUrls.Concat(NamedItemUrls(sources, facts.Items)).Select(static u => u.TrimEnd('/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var prs = new List<ProjectTruthPr>();
        var uncheckedCount = 0;
        foreach (var pull in facts.Pulls)
        {
            var url = UrlOf(pull);
            if (named.Contains(url) || sources.Repos.Contains(pull.Repo, StringComparer.OrdinalIgnoreCase) || OnNamedBranch(sources, pull))
            {
                var (pr, ciChecked) = Pr(pull, url, facts.Summaries, facts.Owner);
                prs.Add(pr);
                uncheckedCount += pr.State != ProjectPrState.Draft && !ciChecked ? 1 : 0;
            }
        }

        var prUrls = prs.Select(static p => p.Url).Concat(named).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<ProjectTruthItem> items = [.. facts.Items.Where(i => CountsItem(i, sources, prUrls))];
        var agents = facts.Agents.Count(a => a.Running && a.Repo is { } repo && sources.Repos.Contains(repo, StringComparer.OrdinalIgnoreCase));
        return new ProjectTruth(prs, items.Count(static i => !i.Done), items.Count(static i => i.Done), items.Count, agents, HealthOf(prs, uncheckedCount, inputs.Now), prs.Exists(static p => p.WaitsOnYou));
    }

    // #4499: the PRs a work item the project names is linked to count for the project, whatever repo they are in
    private static IEnumerable<string> NamedItemUrls(ProjectSources sources, IReadOnlyList<ProjectTruthItem> items) =>
        items.Where(i => i.Item is { } id && (sources.Items?.Contains(id.Value, StringComparer.Ordinal) ?? false)).SelectMany(static i => i.LinkUrls);

    // #4499: an item counts through a PR link the project covers, or when the project names its id
    private static bool CountsItem(ProjectTruthItem item, ProjectSources sources, HashSet<string> prUrls) =>
        item.LinkUrls.Any(u => prUrls.Contains(u.TrimEnd('/'))) || (item.Item is { } id && (sources.Items?.Contains(id.Value, StringComparer.Ordinal) ?? false));

    private static string UrlOf(ReviewPull pull) => (pull.Url ?? string.Create(CultureInfo.InvariantCulture, $"https://github.com/{pull.Repo}/pull/{pull.Number}")).TrimEnd('/');

    // draft > conflict > ciRed > changesRequested > waiting > unknown > ready; a summary counts only when it was decided on the PR's current head. 'CiChecked' is apart from the state:
    // a PR that waits on a reviewer and has no CI result on its head is still unchecked for the health line
    // why: waitsOnYou sits beside the state, so a red PR that asks for the owner's review still waits on the owner; a draft never does, since drafts are not open
    private static (ProjectTruthPr Pr, bool CiChecked) Pr(ReviewPull pull, string url, IReadOnlyDictionary<string, ReviewSummary> summaries, string? owner)
    {
        var summary = HeadSummary(pull, summaries);
        var conflict = ConflictOf(pull);
        var changesRequested = ChangesRequestedOf(pull);
        var redSince = RedSinceOf(pull, summary);
        var (state, waitingOn) = PrState(pull.Draft, conflict == true, summary?.Ci, changesRequested == true, WaitingReviewers(pull));
        var pr = new ProjectTruthPr(url, pull.Repo, pull.Number, pull.Title, state, redSince, waitingOn, WaitsOn(pull, owner))
        {
            Conflict = conflict,
            ChangesRequested = changesRequested,
            RedSince = redSince,
        };
        return (pr, summary?.Ci is ReviewCi.Pass or ReviewCi.Fail);
    }

    private static ReviewSummary? HeadSummary(ReviewPull pull, IReadOnlyDictionary<string, ReviewSummary> summaries) =>
        summaries.TryGetValue(string.Create(CultureInfo.InvariantCulture, $"{pull.Repo}#{pull.Number}"), out var found) && pull.HeadSha is { } head && string.Equals(found.Sha, head, StringComparison.Ordinal) ? found : null;

    private static bool? ConflictOf(ReviewPull pull) => pull.Draft || pull.Mergeable is null ? null : !pull.Mergeable.Value;

    private static DateTimeOffset? RedSinceOf(ReviewPull pull, ReviewSummary? summary) => !pull.Draft && summary?.Ci == ReviewCi.Fail ? RedSince(summary) : null;

    private static bool WaitsOn(ReviewPull pull, string? owner) =>
        !pull.Draft && !string.IsNullOrWhiteSpace(owner) && pull.RequestedReviewers.Contains(owner, StringComparer.OrdinalIgnoreCase);

    private static List<string> WaitingReviewers(ReviewPull pull) =>
        [.. pull.RequestedReviewers.Concat(pull.Reviews.Where(static r => r.NewCommits is > 0).Select(static r => r.Login)).Distinct(StringComparer.Ordinal)];

    private static bool? ChangesRequestedOf(ReviewPull pull) =>
        pull.Draft ? null
        : pull.Reviews.Any(static r => string.Equals(r.State, "CHANGES_REQUESTED", StringComparison.OrdinalIgnoreCase)) ? true
        : pull.ReviewersRead && !pull.Reviews.Any(static r => r.State is null) ? false
        : null;

    private static (ProjectPrState State, string? WaitingOn) PrState(bool draft, bool conflict, ReviewCi? ci, bool changesRequested, List<string> waiting) => (draft, conflict, ci, changesRequested, waiting.Count) switch
    {
        (true, _, _, _, _) => (ProjectPrState.Draft, null),
        (_, true, _, _, _) => (ProjectPrState.Conflict, null),
        (_, _, ReviewCi.Fail, _, _) => (ProjectPrState.CiRed, null),
        (_, _, _, true, _) => (ProjectPrState.ChangesRequested, null),
        (_, _, _, _, > 0) => (ProjectPrState.Waiting, string.Join(", ", waiting)),
        (_, _, ReviewCi.Pass, _, _) => (ProjectPrState.Ready, null),
        _ => (ProjectPrState.Unknown, null),
    };

    // #4506: when the head went red: the failing check's own completed time when the CI read carried one, else when Sindri first saw the head red
    private static DateTimeOffset? RedSince(ReviewSummary? summary) => summary?.FailedAt ?? summary?.At;

    private static bool IsRed(ProjectTruthPr pr) => pr.State == ProjectPrState.CiRed || pr.RedSince is not null;

    private static bool IsBlocked(ProjectTruthPr pr) => IsRed(pr) || pr.Conflict == true || pr.ChangesRequested == true;

    // " for 3 d": how long the oldest red PR has been red, from its CI summary's time and the page's clock; empty without a clock or a red PR with a time
    private static string RedFor(List<ProjectTruthPr> open, DateTimeOffset? now)
    {
        List<DateTimeOffset> times = [.. open.Select(static p => p.RedSince ?? (p.State == ProjectPrState.CiRed ? p.DecidedAt : null)).OfType<DateTimeOffset>()];
        return now is { } at && times.Count > 0 ? " for " + AgeWords.For(at - times.Min()) : string.Empty;
    }

    // " red for 3 d, 2 with conflicts, 1 changes requested": red PRs keep their count and age, then the other causes; with no red PR the number is every blocked PR and the causes follow "blocked:"
    private static string Causes(int red, string age, int conflicts, int changes)
    {
        var extra = (conflicts > 0 ? string.Create(CultureInfo.InvariantCulture, $", {conflicts} with conflicts") : string.Empty) + (changes > 0 ? string.Create(CultureInfo.InvariantCulture, $", {changes} changes requested") : string.Empty);
        return red > 0 ? $" red{age}{extra}" : $" blocked:{extra[1..]}";   // why: no red PR and a blocked one means a cause is set, so extra starts with ", "
    }

    // null when no PR is open (drafts are not open); every count and the sentence read the same open set. A PR is blocked when its CI is red, it cannot merge or a reviewer asks for changes (#4333); offTrack at half blocked or more,
    // atRisk at any, unknown when none is blocked but some have no CI result on their current head, whatever their state ('unknown' counts those, drafts left out). The sentence keeps the red count and adds how long the oldest red
    // PR has been red ("red for 3 d") from the CI summary's own time and the page's clock, then the conflicts and changes requested, then the unchecked tail.
    private static ProjectTruthHealth? HealthOf(List<ProjectTruthPr> prs, int unknown, DateTimeOffset? now)
    {
        List<ProjectTruthPr> open = [.. prs.Where(static p => p.State != ProjectPrState.Draft)];
        if (open.Count == 0)
        {
            return null;
        }

        var red = open.Count(IsRed);
        var conflicts = open.Count(static p => p.Conflict == true);
        var changes = open.Count(static p => p.ChangesRequested == true);
        var blocked = open.Count(IsBlocked);
        var total = open.Count;
        var noun = total == 1 ? "PR" : "PRs";
        var tail = unknown > 0 ? string.Create(CultureInfo.InvariantCulture, $", {unknown} not checked yet") : string.Empty;
        if (blocked == 0)
        {
            return unknown > 0
                ? new ProjectTruthHealth(ProjectTruthLevel.Unknown, string.Create(CultureInfo.InvariantCulture, $"CI not checked yet for {unknown} of {total} {noun}"))
                : new ProjectTruthHealth(ProjectTruthLevel.OnTrack, string.Create(CultureInfo.InvariantCulture, $"On track: {total} open {noun}, none red"));
        }

        var lead = red > 0 ? red : blocked;
        var (level, word) = blocked * 2 >= total ? (ProjectTruthLevel.OffTrack, "Off track") : (ProjectTruthLevel.AtRisk, "At risk");
        return new ProjectTruthHealth(level, string.Create(CultureInfo.InvariantCulture, $"{word}: {lead} of {total} {noun}{Causes(red, RedFor(open, now), conflicts, changes)}{tail}")) { Blocked = blocked };
    }
}
