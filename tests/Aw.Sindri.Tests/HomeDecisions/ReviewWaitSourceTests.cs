using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.HomeDecisions;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Reviews;

namespace Aw.Sindri.Tests.HomeDecisions;

/// <summary>
/// The 'reviews' source (issue 5250) over the stored pull requests: a requested review and new commits are decisions keyed by the pull request and the blocker, answered only by
/// the owner's own review or a stored close. Records that can't be trusted are a failed read, and a box with no profile or no GitHub source is not set up; Home keeps its rows on both.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ReviewWaitSourceTests
{
    private const string Owner = "joi-example";
    private const string Pr = "acme/api#1";

    private static readonly DateTimeOffset _now = ReviewPulls.Day.AddDays(1);
    private static readonly string _requested = HomeDecisionIdentity.PullRequest("acme/api", 1, "review-requested");
    private static readonly string _newCommits = HomeDecisionIdentity.PullRequest("acme/api", 1, "new-commits");

    private readonly FakeReviewFacts _facts = new();
    private readonly InMemoryProfiles _profiles = new();
    private readonly Index _index = new();

    public ReviewWaitSourceTests()
    {
        Login(Owner);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReviewedAt Review(string commit) => new(Owner, commit, NewCommits: null, "APPROVED");

    private void Login(string? login)
    {
        var profile = ProfileRules.Check(new SindriProfile(1, "thor") { Review = login is null ? null : new PrReviewSettings(login) }).Value;
        _profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
    }

    private void Stored(ProjectSourceFreshness? github, params ReviewPull[] pulls) =>
        _ = _facts.With(new ReviewFactsSnapshot(pulls, github, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));

    private void Stored(params ReviewPull[] pulls) => Stored(new ProjectSourceFreshness("github", Usable: true, _now, LastCode: null), pulls);

    private ValueTask<HomeSourceResult> Source(IReadOnlyList<HomeRow>? held = null) => new ReviewWaitSource(_facts, _index, _profiles, new PassThroughScrubber()).Read(held ?? [], _now, Token);

    private async Task<IReadOnlyList<HomeSighting>> Read(IReadOnlyList<HomeRow>? held = null)
    {
        var read = await Source(held);
        Assert.True(read.Read.Ok, read.Read.Reason);
        return read.Sightings;
    }

    // The rows Home holds once the stored pull requests were read.
    private async Task<IReadOnlyList<HomeRow>> Held() => HomePlanFold.Apply([], HomeDecisionReconcile.Plan(await Read(), [], [], _now));

    [Fact]
    public async Task A_requested_review_is_one_sighting_with_the_head_and_the_profile_repo()
    {
        Stored(ReviewPulls.Pull(repo: "Acme/api", requested: [Owner]) with { ProfileRepo = RepoName.From("api") });

        var seen = Assert.Single(await Read());

        Assert.Equal(_requested, seen.Key);
        Assert.Equal(new HomeSurface("reviews", Pr), seen.Surface);
        Assert.Equal((HomeKind.ReviewRequested, "Title 1", "api"), (seen.Row.Kind, seen.Row.Title, seen.Row.Repo?.Value));
        Assert.Equal((ReviewPulls.Head, HomeUrgency.Waiting, "Review the pull request"), (seen.Facts.Head, seen.Urgency, seen.NextAction));
        Assert.Equal(Pr, seen.CardHint?.PrimaryPr);
    }

    [Fact]
    public async Task Commits_after_the_owners_review_are_another_blocker_with_its_own_key()
    {
        Stored(ReviewPulls.Pull(reviews: [Review(ReviewPulls.Old)]));

        var seen = Assert.Single(await Read());

        Assert.Equal(_newCommits, seen.Key);
        Assert.Equal((HomeKind.ReviewNewCommits, "Review the new commits"), (seen.Row.Kind, seen.NextAction));
    }

    [Fact]
    public async Task The_owners_own_pull_request_and_one_ready_to_merge_are_not_reported()
    {
        Stored(
            ReviewPulls.Pull(number: 1, author: Owner, requested: [Owner]),
            ReviewPulls.Pull(number: 2, reviews: [new ReviewedAt("kim-dev", ReviewPulls.Head, NewCommits: 0, "APPROVED")]) with { Mergeable = true });   // 'home-lanes' raises ready-merge rows

        Assert.Empty(await Read());
    }

    [Fact]
    public async Task The_owners_review_on_the_head_answers_the_request()
    {
        Stored(ReviewPulls.Pull(requested: [Owner]));
        var held = await Held();
        Stored(ReviewPulls.Pull(reviews: [Review(ReviewPulls.Head)]));

        var seen = Assert.Single(await Read(held));

        Assert.True(seen.Answered);
        Assert.Equal(_requested, seen.Key);
        Assert.Empty(_index.Asked);
    }

    [Fact]
    public async Task A_review_then_a_push_answers_the_request_and_asks_for_the_new_commits()
    {
        Stored(ReviewPulls.Pull(requested: [Owner], head: ReviewPulls.Old));
        var held = await Held();
        Stored(ReviewPulls.Pull(reviews: [Review(ReviewPulls.Old)]));   // both happened between two passes

        var seen = await Read(held);

        Assert.Equal(_requested, Assert.Single(seen, static s => s.Answered).Key);
        Assert.Equal(_newCommits, Assert.Single(seen, static s => !s.Answered).Key);
    }

    [Fact]
    public async Task A_withdrawn_request_is_only_not_reported()
    {
        Stored(ReviewPulls.Pull(requested: [Owner]));
        var held = await Held();
        Stored(ReviewPulls.Pull());

        Assert.Empty(await Read(held));
    }

    [Fact]
    public async Task A_review_asked_for_again_on_the_same_commit_opens_the_answered_row_and_its_withdrawal_answers_nothing()
    {
        Stored(ReviewPulls.Pull(requested: [Owner]));
        var held = await Held();
        Stored(ReviewPulls.Pull(reviews: [Review(ReviewPulls.Head)]));
        var done = HomePlanFold.Apply(held, HomeDecisionReconcile.Plan(await Read(held), [], held, _now));
        Assert.Equal(HomeState.Done, Assert.Single(done).State);

        Stored(ReviewPulls.Pull(requested: [Owner], reviews: [Review(ReviewPulls.Head)]));
        var again = HomePlanFold.Apply(done, HomeDecisionReconcile.Plan(await Read(), [], done, _now));
        Assert.Equal(HomeState.Open, Assert.Single(again).State);

        Stored(ReviewPulls.Pull(reviews: [Review(ReviewPulls.Head)]));
        Assert.Empty(await Read(again));
    }

    [Fact]
    public async Task A_pull_request_the_records_say_closed_is_answered_and_one_they_do_not_know_is_not()
    {
        Stored(ReviewPulls.Pull(number: 1, requested: [Owner]), ReviewPulls.Pull(number: 2, requested: [Owner]));
        var held = await Held();
        Stored();
        _index.Closed = new Dictionary<string, bool>(StringComparer.Ordinal) { [Pr] = true };

        var seen = Assert.Single(await Read(held));

        Assert.True(seen.Answered);
        Assert.Equal(_requested, seen.Key);
        Assert.Equal([Pr, "acme/api#2"], _index.Asked, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Records_that_cannot_be_trusted_are_a_failed_read_with_the_reason()
    {
        var waiting = ReviewPulls.Pull(requested: [Owner]);

        Stored(new ProjectSourceFreshness("github", Usable: false, LastSync: null, LastCode: null), waiting);
        Assert.Equal("Sindri has not finished its first read of GitHub", await Problem());
        Stored(new ProjectSourceFreshness("github", Usable: true, _now, "AW-CONNECTORS-002"), waiting);
        Assert.Equal("the last read of GitHub failed: AW-CONNECTORS-002", await Problem());
        _ = _facts.Failing(SindriErrors.NotRunning.With("no"));
        Assert.Contains(SindriErrors.NotRunning.Code, await Problem(), StringComparison.Ordinal);
        Stored(waiting);
        Login(login: null);
        Assert.Contains("review.login", await Problem(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_profile_with_no_GitHub_source_is_not_set_up_and_its_held_row_stays_open()
    {
        Stored(ReviewPulls.Pull(requested: [Owner]));
        var held = await Held();
        Stored(github: null);
        Login(login: null);   // nothing is connected: that comes before the missing login

        await AssertNotSetUp(held, "the profile has no GitHub source");
    }

    [Fact]
    public async Task A_box_with_no_profile_yet_is_not_set_up_and_its_held_row_stays_open()
    {
        Stored(ReviewPulls.Pull(requested: [Owner]));
        var held = await Held();
        _ = _facts.Failing(SindriErrors.ProfileMissing.With("no profile yet"));

        await AssertNotSetUp(held, "there is no profile yet");
    }

    [Fact]
    public async Task A_profile_that_does_not_parse_is_a_failed_read()
    {
        _ = _facts.Failing(SindriErrors.ProfileInvalid.With("line 3"));

        Assert.Contains(SindriErrors.ProfileInvalid.Code, await Problem(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_held_row_stays_while_the_records_cannot_say_whether_its_pull_request_closed()
    {
        Stored(ReviewPulls.Pull(requested: [Owner]));
        var held = await Held();
        Stored();
        _index.Closed = null;

        Assert.False((await Source(held)).Read.Ok);
    }

    private async Task AssertNotSetUp(IReadOnlyList<HomeRow> held, string reason)
    {
        var read = await Source(held);

        Assert.Equal(new HomeSourceRead("reviews", Ok: false, reason) { NotSetUp = true }, read.Read);
        Assert.Empty(read.Sightings);
        Assert.Equal(HomeState.Open, Assert.Single(held).State);
        Assert.True(HomeDecisionReconcile.Plan(read.Sightings, [read.Read], held, _now).IsEmpty);
    }

    // The reason of a read that failed, as opposed to a source that is not set up.
    private async Task<string?> Problem()
    {
        var read = await Source();
        Assert.Equal((false, false), (read.Read.Ok, read.Read.NotSetUp));
        Assert.Empty(read.Sightings);
        return read.Read.Reason;
    }

    private sealed class Index : IOpenPrIndex
    {
        public IReadOnlyDictionary<string, bool>? Closed { get; set; } = new Dictionary<string, bool>(StringComparer.Ordinal);

        public IReadOnlyList<string> Asked { get; private set; } = [];

        ValueTask<Result<IReadOnlyDictionary<string, bool>?>> IOpenPrIndex.Closed(IReadOnlyList<string> prs, CancellationToken cancellationToken)
        {
            Asked = prs;
            return ValueTask.FromResult(Results.Success(Closed));
        }
    }
}
