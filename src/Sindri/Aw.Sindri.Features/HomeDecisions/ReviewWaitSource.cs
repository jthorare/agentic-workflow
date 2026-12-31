using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>
/// The 'reviews' source (issue 5250): each open pull request of somebody else that waits on the owner's review, by the same rule as the Reviews list
/// (<see cref="ReviewListBuilder.Classify"/>): a requested review, or commits after the owner's last one. It reads Context's stored records only; nothing here calls GitHub.
/// A held row is reported as answered on two facts: the owner's review is on the commit the row asked about or on the head, or the stored record says the pull request
/// closed. A withdrawn request, or a pull request the records no longer hold, is only not reported. A pull request ready to merge is not reported here: 'home-lanes' has that row.
/// A box with no profile yet, or a profile with no GitHub source, is not set up and not a failed read; a missing 'review.login' is a failed read.
/// </summary>
/// <param name="reviews">The stored open pull requests and the GitHub source's state.</param>
/// <param name="index">Which pull requests a stored record says closed.</param>
/// <param name="approvals">The profile: 'review.login' is the owner, so no GitHub call is needed to know who that is.</param>
/// <param name="scrubber">Scrubs the title and the author before they reach a row.</param>
internal sealed class ReviewWaitSource(IReviewFacts reviews, IOpenPrIndex index, IApprovedProfile approvals, ITextScrubber scrubber) : IHomeDecisionSource
{
    /// <summary>The source's name.</summary>
    internal const string SourceName = "reviews";

    /// <summary>The review kinds' reason weight (home spec §4.2 defaults).</summary>
    internal const int Weight = 5;

    /// <summary>The longest pull request title a row carries.</summary>
    internal const int TitleChars = 160;

    private const string Requested = "review-requested";
    private const string NewCommits = "new-commits";
    private const string FirstRead = "Sindri has not finished its first read of GitHub";

    public string Name => SourceName;

    public async ValueTask<HomeSourceResult> Read(IReadOnlyList<HomeRow> held, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(held);
        var stored = await reviews.ReadPulls(cancellationToken).ConfigureAwait(false);
        if (Unusable(stored) is { } stopped)
        {
            return stopped;
        }

        // why: after the records, so a box with no GitHub source says that and not that a login is missing
        var (login, unknown) = await Login(cancellationToken).ConfigureAwait(false);
        if (login is null)
        {
            return HomeSourceResult.Failed(SourceName, unknown);
        }

        var pulls = stored.Value.Pulls;
        List<HomeSighting> asks = [.. pulls.SelectMany(p => Ask(p, login, now))];
        var answered = await Answered(Quiet(held, asks), pulls, login, cancellationToken).ConfigureAwait(false);
        if (answered.IsError)
        {
            return HomeSourceResult.Failed(SourceName, "the closed pull requests could not be read: " + answered.Error.Code);
        }

        return answered.Value is { } answers ? HomeSourceResult.Good(SourceName, [.. asks, .. answers]) : HomeSourceResult.Failed(SourceName, FirstRead);
    }

    // The owner's GitHub login as the profile stores it, or why it is not known.
    private async ValueTask<(string? Login, string Problem)> Login(CancellationToken cancellationToken)
    {
        var profile = await approvals.ForRead(cancellationToken).ConfigureAwait(false);
        if (profile.IsError)
        {
            return (null, "the profile could not be read: " + profile.Error.Code);
        }

        var login = profile.Value?.Profile.Review?.Login;
        if (string.IsNullOrWhiteSpace(login))
        {
            return (null, "your GitHub login is not set (review.login in the profile)");
        }

        return (login, string.Empty);
    }

    // What the pass says when the stored pull requests can't be used, or null when they can. No profile and no GitHub source are not set up: nothing failed there.
    private static HomeSourceResult? Unusable(Result<ReviewFactsSnapshot> stored)
    {
        if (stored.IsError)
        {
            return string.Equals(stored.Error.Code, SindriErrors.ProfileMissing.Code, StringComparison.Ordinal)
                ? HomeSourceResult.NotSetUp(SourceName, "there is no profile yet")
                : HomeSourceResult.Failed(SourceName, "the stored pull requests could not be read: " + stored.Error.Code);
        }

        // why: after a failed pull the records may be old (a review given since, a request withdrawn), so neither an ask nor a silence is worth anything
        return stored.Value.Github switch
        {
            null => HomeSourceResult.NotSetUp(SourceName, "the profile has no GitHub source"),
            { LastCode: { } code } => HomeSourceResult.Failed(SourceName, "the last read of GitHub failed: " + code),
            { Usable: false } => HomeSourceResult.Failed(SourceName, FirstRead),
            _ => null,
        };
    }

    // The held rows this source reported and does not ask for now.
    private static List<(HomeRow Row, HomeSurface Surface)> Quiet(IReadOnlyList<HomeRow> held, List<HomeSighting> asks)
    {
        var asked = asks.Select(static a => a.Key).ToHashSet(StringComparer.Ordinal);
        return [.. held
            .Where(h => h.Decision is { } decision && !asked.Contains(decision.Key))
            .SelectMany(static h => (h.Decision?.Surfaces ?? []).Where(static s => string.Equals(s.Source, SourceName, StringComparison.Ordinal)).Select(s => (h, s)))];
    }

    // The quiet rows a stored fact answers; null when the records can't say whether a pull request closed.
    private async ValueTask<Result<List<HomeSighting>?>> Answered(List<(HomeRow Row, HomeSurface Surface)> quiet, IReadOnlyList<ReviewPull> pulls, string login, CancellationToken cancellationToken)
    {
        var open = new Dictionary<string, ReviewPull>(StringComparer.Ordinal);
        foreach (var pull in pulls)
        {
            _ = open.TryAdd(BoardPr.Format(pull.Repo, pull.Number), pull);
        }

        List<HomeSighting> answers = [.. quiet.Where(q => open.TryGetValue(q.Surface.Ref, out var pull) && Reviewed(q.Row, pull, login)).Select(static q => HomeSighting.AnsweredOf(q.Row, q.Surface))];
        var gone = quiet.Where(q => !open.ContainsKey(q.Surface.Ref)).ToList();
        if (gone.Count == 0)
        {
            return answers;
        }

        var closed = await index.Closed([.. gone.Select(static q => q.Surface.Ref).Distinct(StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false);
        if (closed.IsError || closed.Value is null)
        {
            return closed.IsError ? closed.Error : Results.Success<List<HomeSighting>?>(value: null);
        }

        answers.AddRange(gone.Where(q => closed.Value.ContainsKey(q.Surface.Ref)).Select(static q => HomeSighting.AnsweredOf(q.Row, q.Surface)));
        return answers;
    }

    // Whether the owner gave a review since the row asked, on the commit it asked about or on the head.
    private static bool Reviewed(HomeRow row, ReviewPull pull, string login)
    {
        var facts = row.Decision?.Facts;
        return ReviewOf(pull, login) is { } review
            && !string.Equals(facts?.Version, Round(review), StringComparison.Ordinal)
            && (Same(review.Commit, facts?.Head) || Same(review.Commit, pull.HeadSha));
    }

    private static ReviewedAt? ReviewOf(ReviewPull pull, string login) => pull.Reviews.FirstOrDefault(r => Same(r.Login, login));

    // why: the round is the commit of the owner's last review, so a review asked for again on the same commit is a new ask
    private static string Round(ReviewedAt? review) => "after:" + (review?.Commit ?? "none");

    private static bool Same(string? one, string? two) => string.Equals(one, two, StringComparison.OrdinalIgnoreCase);

    // The pull request's one ask, or none: the owner's own pull requests never wait on the owner's review.
    private IEnumerable<HomeSighting> Ask(ReviewPull pull, string login, DateTimeOffset now)
    {
        if (Same(pull.Author, login) || ReviewListBuilder.Classify(login, pull) is not { } wait)
        {
            yield break;
        }

        var requested = wait.Kind == ReviewWaitingKind.Requested;
        var pr = BoardPr.Format(pull.Repo, pull.Number);
        yield return new HomeSighting(
            HomeDecisionIdentity.PullRequest(pull.Repo, pull.Number, requested ? Requested : NewCommits),
            new HomeSurface(SourceName, pr),
            Row(pull, requested ? HomeKind.ReviewRequested : HomeKind.ReviewNewCommits, wait.Text, now),
            new HomeDecisionFacts(Version: Round(ReviewOf(pull, login)), Head: pull.HeadSha),
            HomeUrgency.Waiting,
            requested ? "Review the pull request" : "Review the new commits",
            CardHint: new HomeCardHint(PrimaryPr: pr));
    }

    private HomeRow Row(ReviewPull pull, HomeKind kind, string why, DateTimeOffset now)
    {
        var link = string.Create(CultureInfo.InvariantCulture, $"gh:pr:{pull.Repo}#{pull.Number}");
        return new HomeRow(
            HomeRowId.From(link),
            Version: 1,
            kind,
            HomeGroup.NeedsYou,
            SafeText.Clean(scrubber, pull.Title, TitleChars),
            [new HomeFact(HomeFactKind.Why, why), new HomeFact(HomeFactKind.Ref, string.Create(CultureInfo.InvariantCulture, $"#{pull.Number}")), new HomeFact(HomeFactKind.From, SafeText.Clean(scrubber, pull.Author, 64))],
            WaitsOn: "you",
            pull.UpdatedAt,
            new HomeRank(Blocks: 0, Weight, SinceRank: 0, Position: 0),
            BlocksList: [],
            [new HomeLink("pr", HomeRowId.From(link), string.Create(CultureInfo.InvariantCulture, $"PR {pull.Number}"))],
            HomeState.Open,
            SnoozeUntil: null,
            DoneAt: null,
            Actions: ["review"],
            new HomeSource(SourceName, now, Connection: null),
            pull.ProfileRepo);
    }
}
