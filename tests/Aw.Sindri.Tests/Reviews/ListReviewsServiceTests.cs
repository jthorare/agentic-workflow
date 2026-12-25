using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.ListReviews;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Reviews;

/// <summary>The Reviews list's read of the approved profile (#3435).</summary>
[Lane(TestLane.Unit)]
public sealed class ListReviewsServiceTests
{
    private readonly ViewsHarness _v = new();
    private readonly FakeGitHubAccount _account = new() { State = GitHubAccountState.Connected, Connection = "github:work", Login = "joi-example" };
    private readonly FakePullRequests _forge = new(["github.com"]);
    private readonly FakeReviewFacts _facts = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ListReviewsService Service(ReviewHeadReads? heads = null)
    {
        var summaries = new StoredReviewSummaries(new NoSummaries(), heads ?? new ReviewHeadReads(_v.Slice.Clock));
        return new ListReviewsService(_v.Slice.Profiles, _facts, new FakeReviewProjects(), summaries, new ReviewAccountReader(_account, _forge), _v.Progress, _v.Slice.Clock);
    }

    [Fact]
    public async Task An_invalid_live_profile_reads_the_list_like_no_profile()
    {
        _v.Slice.Profiles.Live = SindriErrors.ProfileInvalid.With("/home/thor/profile.yaml: line 3: unknown key 'tennant'");

        var result = await Service().Handle(new ListReviewsRequest(), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal("joi-example", result.Value.Login);
        Assert.Null(result.Value.Connect);
    }

    [Fact]
    public async Task The_list_answers_without_asking_the_forge()   // the app waits for this answer on every page, so a PR with unread CI must not cost a GitHub call here (#5996)
    {
        var pull = _forge.Add(new PullRepo("github.com", "acme", "api"), "feat/x", ReviewPulls.Head);
        _ = _facts.With(new ReviewFactsSnapshot([ReviewPulls.Pull(author: "joi-example", url: pull.Link)], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));

        var result = await Service().Handle(new ListReviewsRequest(), Token);

        _ = Assert.Single(result.Value.Groups.SelectMany(static g => g.Sections).SelectMany(static s => s.Rows));
        Assert.Empty(_forge.Calls);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]   // a repo is read already: the list has its own state
    public async Task The_list_offers_the_repos_it_could_read_while_none_is_read(bool synced, bool offered)
    {
        var github = synced ? new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null) : null;
        _ = _facts.With(new ReviewFactsSnapshot([], github, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])) { Unread = ["acme/app"] });

        var result = await Service().Handle(new ListReviewsRequest(), Token);

        Assert.Equal(offered ? ["acme/app"] : null, result.Value.Unread);
    }

    [Fact]
    public async Task A_refused_repo_sets_the_not_read_reason_on_its_unread_rows_and_not_on_other_repos()
    {
        var heads = new ReviewHeadReads(_v.Slice.Clock);
        _ = heads.MarkRefused("acme/locked");
        _ = _facts.With(new ReviewFactsSnapshot(
            [ReviewPulls.Pull(repo: "acme/locked", number: 1, author: "joi-example"), ReviewPulls.Pull(repo: "acme/api", number: 2, author: "joi-example")],
            Github: null,
            new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));

        var result = await Service(heads).Handle(new ListReviewsRequest(), Token);

        var rows = result.Value.Groups.SelectMany(static g => g.Sections).SelectMany(static s => s.Rows).ToDictionary(static r => r.Repo, StringComparer.Ordinal);
        Assert.Equal((ReviewRequiredState.NotRead, "GitHub refused github:work for acme/locked"), (rows["acme/locked"].RequiredState, rows["acme/locked"].NotReadReason));
        Assert.Equal((ReviewRequiredState.NotRead, null), (rows["acme/api"].RequiredState, rows["acme/api"].NotReadReason));
    }

    private sealed class NoSummaries : IReviewSummaries
    {
        public ValueTask<Result<ReviewSummary?>> Read(ReviewPullRef pull, string sha, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<ReviewSummary?>> Newest(ReviewPullRef pull, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewSummary?>(value: null));

        public ValueTask<Result<Unit>> Write(ReviewPullRef pull, ReviewSummary summary, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }
}
