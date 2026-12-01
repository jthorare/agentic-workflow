using System.Globalization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.Home;

/// <summary>The 'review-requested' and 'review-new-commits' rows (home spec §3.2): one per PR in the Reviews list's Waiting on you group, from the 'home-reviews' collector.</summary>
public static class HomeReviewRows
{
    /// <summary>The collector's name, which is each row's source.</summary>
    public const string SourceName = "home-reviews";

    /// <summary>The weight of both review reasons (home spec §4.2 defaults).</summary>
    public const int Weight = 5;

    /// <summary>The row id of a PR: 'gh:pr:&lt;owner/name&gt;#&lt;number&gt;'.</summary>
    /// <param name="repo">owner/name.</param>
    /// <param name="number">The PR number.</param>
    /// <returns>The row id.</returns>
    public static HomeRowId IdOf(string repo, int number)
    {
        ArgumentNullException.ThrowIfNull(repo);
        return HomeRowId.From(string.Concat("gh:pr:", repo, "#", number.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>The row for a PR that waits on the owner: the why chip is the list's own words, Since is the PR's open time for a request and its newest activity for new commits.</summary>
    /// <param name="pull">The Reviews list row; its Waiting must be set.</param>
    /// <param name="readAt">When the collector read the list.</param>
    /// <param name="scrubber">Scrubs the title and author before they reach the ledger.</param>
    /// <returns>The row to raise, with no edges.</returns>
    public static HomeRaise Waiting(ReviewRow pull, DateTimeOffset readAt, ITextScrubber scrubber)
    {
        ArgumentNullException.ThrowIfNull(pull);
        ArgumentNullException.ThrowIfNull(scrubber);
        var requested = pull.Waiting == ReviewWaitingKind.Requested;
        var row = new HomeRow(
            IdOf(pull.Repo, pull.Number),
            Version: 1,
            requested ? HomeKind.ReviewRequested : HomeKind.ReviewNewCommits,
            HomeGroup.NeedsYou,
            scrubber.Scrub(pull.Title),
            [
                new HomeFact(HomeFactKind.Why, pull.WaitingText ?? (requested ? "review requested" : "reviewed, new commits")),
                new HomeFact(HomeFactKind.Ref, "#" + pull.Number.ToString(CultureInfo.InvariantCulture)),
                new HomeFact(HomeFactKind.From, scrubber.Scrub(pull.Author)),
            ],
            WaitsOn: "you",
            requested ? pull.OpenedAt : pull.LastActivity,
            new HomeRank(Blocks: 0, Weight, SinceRank: 0, Position: 0),
            BlocksList: [],
            Links: [],
            HomeState.Open,
            SnoozeUntil: null,
            DoneAt: null,
            Actions: ["open-review", "approve", "comment", "hand-to-agent"],
            new HomeSource(SourceName, readAt, Connection: null));
        return new HomeRaise(row, Edges: []);
    }
}
