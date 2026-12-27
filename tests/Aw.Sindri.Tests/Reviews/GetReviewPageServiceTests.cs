using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.GetReviewPage;
using Aw.Sindri.Infrastructure.Reviews;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Reviews;

/// <summary>The PR page's read (PR review page spec §6.2, §9): the refusals before any forge call, the page built and cached, a head that moves, and the cache answering when the forge can't be reached.</summary>
[Lane(TestLane.Integration)]
public sealed class GetReviewPageServiceTests : IDisposable
{
    private const string Head = "a1b2c3d4e5f60718293a4b5c6d7e8f9012345678";
    private readonly SliceHarness _h = new();
    private readonly TempHome _home = new();
    private readonly FakePullRequests _forge = new(["github.com"]) { SelfLogin = "sindri-agent" };
    private readonly FakeReviewPageStore _store = new FakeReviewPageStore().Syncing("acme/api");
    private readonly FileReviewSummaries _summaries;
    private readonly FakePull _pull;
    private readonly GetReviewPageService _service;

    public GetReviewPageServiceTests()
    {
        var home = new FakeSindriHome(_home.Path);
        _summaries = new FileReviewSummaries(home);
        _service = new GetReviewPageService(_h.Profiles, _store, new ReviewPageReader(_forge), new ReviewPageFactsReader(_forge, new FakeReviewEvidence(), new Status(), _h.Clock), new ReviewPageCache(new FileReviewPages(home, _h.Clock), _summaries, new Status(), _h.Clock), new FakeGitHubAccount());
        var pull = _pull = _forge.Add(new PullRepo("github.com", "acme", "api"), 2071, "feat/x", Head);
        pull.Title = "Add retry budget";
        pull.Author = "sam-dev";
        _forge.SeedFiles(pull.Link, [new PullFile("src/A.cs", PreviousPath: null, PullFileStatus.Modified, Additions: 1, Deletions: 0, "@@ -1 +1 @@\n-a\n+b")], new Dictionary<string, string>(StringComparer.Ordinal));
        pull.Checks = new PullChecks(PullChecksState.Failing, Head, ["ui"], Passed: 0, Pending: 0, Runs: [new PullCheckRun("ui", "actions", "failure", Head)]);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    private async Task Approve(string? login = "joi-example")
    {
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Review: login is null ? null : new PrReviewSettings(login))).Value;
        _ = await _h.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
    }

    private ValueTask<Result<ReviewPageModel>> Read(string owner = "acme", string repo = "api", int number = 2071) => _service.Handle(new GetReviewPageRequest(owner, repo, number), Token);

    [Theory]
    [InlineData("..", "api", 1)]
    [InlineData("acme", "a/b", 1)]
    [InlineData("acme", "api", 0)]
    public async Task A_path_segment_that_fails_GitHubs_rules_is_refused_before_anything_is_read(string owner, string repo, int number)
    {
        await Approve();

        Assert.Equal(SindriErrors.InvalidInput.Code, (await Read(owner, repo, number)).Error.Code);
        Assert.Empty(_store.Asked);
        Assert.Empty(_forge.Calls);
    }

    [Fact]
    public async Task Without_a_login_the_page_is_refused_before_the_forge_is_asked()
    {
        await Approve(login: null);

        var error = (await Read()).Error;

        Assert.Equal((SindriErrors.ReviewNoLogin.Code, ErrorKind.Conflict), (error.Code, error.Kind));
        Assert.Empty(_forge.Calls);
    }

    [Fact]
    public async Task A_repo_sindri_does_not_sync_is_refused_before_the_forge_is_asked()
    {
        await Approve();

        var error = (await Read(repo: "other")).Error;

        Assert.Equal(SindriErrors.ReviewNotSynced.Code, error.Code);
        Assert.Equal("Sindri doesn't sync acme/other. Add it to `context.sources.github.repos`.", error.Message);
        Assert.Empty(_forge.Calls);
    }

    [Fact]
    public async Task A_pr_the_forge_does_not_have_is_not_found()
    {
        await Approve();

        Assert.Equal((SindriErrors.ReviewPrNotFound.Code, "PR not found"), ((await Read(number: 9999)).Error.Code, (await Read(number: 9999)).Error.Message));
    }

    [Fact]
    public async Task The_page_is_built_from_the_forge_cached_and_its_summary_stored_for_the_list()
    {
        await Approve();

        var page = (await Read()).Value;

        Assert.Equal((Head, "sam-dev", false, false), (page.Pr.Head.Sha, page.Pr.Author, page.Pr.Yours, page.Pr.PostsFixThreads));
        Assert.Equal("src/A.cs", Assert.Single(page.Diff.Groups.SelectMany(static g => g.Files)).Path);
        var cached = (await new FileReviewPages(new FakeSindriHome(_home.Path), _h.Clock).Newest(new ReviewPullRef("acme", "api", 2071), Token)).Value;
        Assert.Equal(Head, cached?.Page.Pr.Head.Sha);
        var summary = (await _summaries.Read(new ReviewPullRef("acme", "api", 2071), Head, Token)).Value;
        Assert.Equal(ReviewCi.Fail, summary?.Ci);
    }

    [Fact]
    public async Task A_later_page_read_of_the_same_red_head_keeps_when_that_head_was_first_seen_red()
    {
        await Approve();
        _ = (await Read()).Value;
        _h.Clock.Advance(TimeSpan.FromDays(3));

        _ = (await Read()).Value;

        var summary = (await _summaries.Read(new ReviewPullRef("acme", "api", 2071), Head, Token)).Value;
        Assert.Equal((ReviewCi.Fail, KnownInstants.Epoch), (summary?.Ci, summary?.At));
    }

    [Fact]
    public async Task The_stored_summary_keeps_when_the_failing_check_completed_and_a_later_read_with_no_time_keeps_it()
    {
        var completed = KnownInstants.Epoch.AddDays(-2);
        _pull.Checks = new PullChecks(PullChecksState.Failing, Head, ["ui"], Passed: 0, Pending: 0, Runs: [new PullCheckRun("ui", "actions", "failure", Head, CompletedAt: completed)]);
        await Approve();
        _ = (await Read()).Value;
        _h.Clock.Advance(TimeSpan.FromDays(3));
        _pull.Checks = new PullChecks(PullChecksState.Failing, Head, ["ui"], Passed: 0, Pending: 0, Runs: [new PullCheckRun("ui", "actions", "failure", Head)]);

        _ = (await Read()).Value;

        var summary = (await _summaries.Read(new ReviewPullRef("acme", "api", 2071), Head, Token)).Value;
        Assert.Equal((KnownInstants.Epoch, (DateTimeOffset?)completed), (summary?.At, summary?.FailedAt));
    }

    [Fact]
    public async Task The_header_links_the_issue_keys_the_title_and_the_branch_name_next_to_the_records_own()
    {
        await Approve();
        _pull.Title = "ENG-12 add retry budget";
        var pull = _forge.Add(new PullRepo("github.com", "acme", "api"), 2072, "joi/ops-7-fix-queue", Head);
        pull.Title = "ENG-12 add retry budget";
        pull.Author = "sam-dev";
        _ = _store.With(new ReviewPageStored(Title: null, Author: null, Draft: false, Url: null, UpdatedAt: null, ["WEB-1"], new ReviewPageLibraryFacts(Error: null, [], Doc: null, [], [], Hidden: 0), ["ENG", "OPS"]));

        var page = await Read(number: 2072);

        Assert.Equal(["WEB-1", "ENG-12", "OPS-7"], page.Value.Pr.Issues.Select(i => i.Key), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_credential_that_posts_as_the_author_makes_the_pr_one_a_fix_thread_can_be_posted_on()
    {
        await Approve();
        _forge.Pulls[0].Author = "sindri-agent";

        var pr = (await Read()).Value.Pr;

        Assert.Equal((false, true), (pr.Yours, pr.PostsFixThreads));
    }

    [Fact]
    public async Task A_head_that_moves_twice_shows_the_newest_reads_with_the_moving_banner()
    {
        await Approve();
        foreach (var head in new[] { new string('1', 40), new string('2', 40), new string('3', 40), Head })
        {
            _forge.HeadScript.Enqueue(head);
        }

        var page = (await Read()).Value;

        Assert.Equal(("The PR is moving; reload when it settles.", Head), (page.Moving?.Text, page.Pr.Head.Sha));
    }

    [Fact]
    public async Task A_head_that_moves_once_is_read_again_and_shows_no_banner()
    {
        await Approve();
        foreach (var head in new[] { new string('1', 40), new string('2', 40), new string('2', 40), new string('2', 40) })
        {
            _forge.HeadScript.Enqueue(head);
        }

        var page = (await Read()).Value;

        Assert.Null(page.Moving);
        Assert.Equal(new string('2', 40), page.Pr.Head.Sha);
    }

    private ValueTask<Result<ReviewPageModel>> ReadCached() => _service.Handle(new GetReviewPageRequest("acme", "api", 2071) { Cached = true }, Token);

    [Fact]
    public async Task A_cached_ask_answers_the_cached_page_without_a_forge_call_and_says_a_newer_read_follows()
    {
        await Approve();
        _ = (await Read()).Value;
        var calls = _forge.Calls.Count;
        _h.Clock.Advance(TimeSpan.FromMinutes(14));

        var page = (await ReadCached()).Value;

        Assert.Equal(calls, _forge.Calls.Count);
        Assert.Equal(("as of 00:00, reading a newer copy", KnownInstants.Epoch, Head), (page.Offline?.Text, page.Offline?.CachedAt, page.Pr.Head.Sha));
    }

    [Fact]
    public async Task A_cached_ask_with_nothing_cached_reads_the_forge()
    {
        await Approve();

        var page = (await ReadCached()).Value;

        Assert.NotEmpty(_forge.Calls);
        Assert.Null(page.Offline);
    }

    [Fact]
    public async Task A_cached_ask_from_a_caller_with_fewer_docs_reads_the_forge_and_not_the_cache()
    {
        await Approve();
        _ = (await Read()).Value;
        var calls = _forge.Calls.Count;
        _store.FullAudience = false;

        var page = (await ReadCached()).Value;

        Assert.True(_forge.Calls.Count > calls);
        Assert.Null(page.Offline);
    }

    [Fact]
    public async Task An_unreachable_forge_gives_a_caller_with_fewer_docs_no_cached_page()
    {
        await Approve();
        _ = (await Read()).Value;
        _forge.GetFailure = SindriErrors.ForgeUnavailable.With("github can't be reached");
        _store.FullAudience = false;

        var error = (await Read()).Error;

        Assert.Equal(SindriErrors.ReviewOfflineUncached.Code, error.Code);
    }

    [Fact]
    public async Task A_read_by_a_caller_with_fewer_docs_leaves_the_owners_cached_page()
    {
        await Approve();
        _ = (await Read()).Value;
        _h.Clock.Advance(TimeSpan.FromMinutes(5));
        _store.FullAudience = false;
        _ = (await Read()).Value;
        _store.FullAudience = true;
        _forge.GetFailure = SindriErrors.ForgeUnavailable.With("github can't be reached");

        var page = (await Read()).Value;

        Assert.Equal(KnownInstants.Epoch, page.Offline?.CachedAt);
    }

    [Fact]
    public async Task When_the_forge_cannot_be_reached_the_newest_cached_page_answers_with_the_time_it_was_cached()
    {
        await Approve();
        _ = (await Read()).Value;
        _forge.GetFailure = SindriErrors.ForgeUnavailable.With("github can't be reached");
        _h.Clock.Advance(TimeSpan.FromMinutes(14));

        var page = (await Read()).Value;

        Assert.Equal(("as of 00:00, the PR may have moved", KnownInstants.Epoch), (page.Offline?.Text, page.Offline?.CachedAt));
        Assert.Equal(Head, page.Pr.Head.Sha);
    }

    [Fact]
    public async Task When_the_forge_cannot_be_reached_and_nothing_is_cached_the_answer_is_503()
    {
        await Approve();
        _forge.GetFailure = SindriErrors.ForgeUnavailable.With("github can't be reached");

        var error = (await Read()).Error;

        Assert.Equal((SindriErrors.ReviewOfflineUncached.Code, ErrorKind.Unavailable, "Offline, and this PR isn't cached yet"), (error.Code, error.Kind, error.Message));
    }

    [Fact]
    public async Task A_forge_that_refuses_the_credential_still_serves_the_cache_and_names_the_refusal()
    {
        await Approve();
        _ = (await Read()).Value;
        _forge.GetFailure = SindriErrors.ForgeRefused.With("bad credentials");

        var page = (await Read()).Value;

        Assert.Equal(Head, page.Pr.Head.Sha);
        Assert.Contains("GitHub refused: SND-FORGE-002", page.Offline?.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_forge_that_refuses_the_credential_with_nothing_cached_names_the_refusal_in_the_503()
    {
        await Approve();
        _forge.GetFailure = SindriErrors.ForgeRefused.With("bad credentials");

        var error = (await Read()).Error;

        Assert.Equal((SindriErrors.ReviewOfflineUncached.Code, ErrorKind.Unavailable), (error.Code, error.Kind));
        Assert.Contains("GitHub refused: SND-FORGE-002", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task When_no_forge_is_configured_the_page_surfaces_no_forge_instead_of_offline()
    {
        await Approve();
        _forge.GetFailure = SindriErrors.NoForge.With("the profile has no workflow.forge.adapter");

        var error = (await Read()).Error;

        Assert.Equal(SindriErrors.NoForge.Code, error.Code);
    }

    [Fact]
    public async Task A_failed_files_read_makes_error_panels_not_a_failed_page()
    {
        await Approve();
        _forge.FilesFailure = SindriErrors.ForgeUnavailable.With("github returned 502");

        var page = (await Read()).Value;

        Assert.Equal(("error", "Couldn't read the diff: github returned 502"), (page.Diff.State, page.Diff.Text));
        Assert.Null(page.Offline);
    }

    [Fact]
    public async Task A_page_read_of_a_project_with_no_checks_stores_no_required_count_so_the_list_keeps_No_required_checks()
    {
        await Approve();

        _ = (await Read()).Value;

        var summary = (await _summaries.Read(new ReviewPullRef("acme", "api", 2071), Head, Token)).Value;
        Assert.NotNull(summary);
        Assert.Null(summary.RequiredOpen);
    }

    [Fact]
    public async Task A_page_read_whose_files_read_fails_keeps_the_stored_required_count()
    {
        var pull = new ReviewPullRef("acme", "api", 2071);
        _ = await _summaries.Write(pull, new ReviewSummary(Head, ReviewCi.Fail, RequiredOpen: 2, _h.Clock.GetUtcNow()), Token);
        await Approve();
        _forge.FilesFailure = SindriErrors.ForgeUnavailable.With("github returned 502");

        _ = (await Read()).Value;

        var summary = (await _summaries.Read(pull, Head, Token)).Value;
        Assert.Equal(2, summary?.RequiredOpen);
    }

    private sealed class Status : IProjectorStatus
    {
        public ViewsStatus Current { get; } = new(1, 1, ProjectedAt: null, Rebuilding: false, Stalled: false, StalledAt: null, StalledType: null);

        public ValueTask<Result<Unit>> WaitFor(long sequence, TimeSpan limit, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }

    [Fact]
    public async Task An_invalid_live_profile_reads_the_page_like_no_profile()
    {
        var none = await Read();
        _h.Profiles.Live = SindriErrors.ProfileInvalid.With("/home/thor/profile.yaml: line 3: unknown key 'tennant'");

        var invalid = await Read();

        Assert.Equal(none.IsError ? none.Error.Code : "ok", invalid.IsError ? invalid.Error.Code : "ok");
    }

    [Fact]
    public async Task A_jev_guide_is_cached_per_head_sha_and_reclassified_when_head_or_model_changes()
    {
        await Approve();
        var home = new FakeSindriHome(_home.Path);
        var classifier = new FakeReviewGuideClassifier(
            input => ReviewGuideBuilder.FromScores(input, new Dictionary<string, ReviewGuideFile>(StringComparer.Ordinal)
            {
                ["src/A.cs"] = new("src/A.cs", ReviewGuideBuilder.MustReviewKey, 2.9, "logic", ["auth"]),
            }, "jev-1.16.0"),
            model: "jev-1.16.0");
        var service = WithGuide(home, classifier);

        var first = (await service.Handle(new GetReviewPageRequest("acme", "api", 2071), Token)).Value;
        var second = (await service.Handle(new GetReviewPageRequest("acme", "api", 2071), Token)).Value;

        Assert.Equal(1, classifier.Calls);
        Assert.Equal(("jev", "jev-1.16.0"), (first.Guide?.Source, first.Guide?.Model));
        Assert.Equal(("jev", "jev-1.16.0"), (second.Guide?.Source, second.Guide?.Model));

        // Model upgrade is a deliberate cache miss even on the same headSha.
        classifier.Model = "jev-1.17.0";
        classifier.Handler = input => ReviewGuideBuilder.FromScores(input, new Dictionary<string, ReviewGuideFile>(StringComparer.Ordinal)
        {
            ["src/A.cs"] = new("src/A.cs", ReviewGuideBuilder.MustReviewKey, 2.8, "logic", []),
        }, "jev-1.17.0");
        var upgraded = (await service.Handle(new GetReviewPageRequest("acme", "api", 2071), Token)).Value;

        Assert.Equal(2, classifier.Calls);
        Assert.Equal("jev-1.17.0", upgraded.Guide?.Model);

        // Moving to a new headSha invokes the classifier again.
        var nextHead = new string('b', 40);
        _forge.HeadScript.Enqueue(nextHead);
        _forge.HeadScript.Enqueue(nextHead);
        var moved = (await service.Handle(new GetReviewPageRequest("acme", "api", 2071), Token)).Value;

        Assert.Equal(3, classifier.Calls);
        Assert.Equal(nextHead, moved.Pr.Head.Sha);
    }

    [Fact]
    public async Task A_heuristic_fallback_guide_is_not_permanently_cached_so_jev_recovery_upgrades_the_same_head()
    {
        await Approve();
        var home = new FakeSindriHome(_home.Path);
        var classifier = new FakeReviewGuideClassifier(ReviewGuideBuilder.BuildHeuristic, model: "jev-1.16.0");
        var service = WithGuide(home, classifier);

        var fallback = (await service.Handle(new GetReviewPageRequest("acme", "api", 2071), Token)).Value;
        Assert.Equal("heuristic", fallback.Guide?.Source);
        Assert.Null(fallback.Guide?.Model);
        Assert.Equal(1, classifier.Calls);

        classifier.Handler = input => ReviewGuideBuilder.FromScores(input, new Dictionary<string, ReviewGuideFile>(StringComparer.Ordinal)
        {
            ["src/A.cs"] = new("src/A.cs", ReviewGuideBuilder.MustReviewKey, 2.9, "logic", []),
        }, "jev-1.16.0");
        var recovered = (await service.Handle(new GetReviewPageRequest("acme", "api", 2071), Token)).Value;
        var cached = (await service.Handle(new GetReviewPageRequest("acme", "api", 2071), Token)).Value;

        Assert.Equal(2, classifier.Calls);
        Assert.Equal(("jev", "jev-1.16.0"), (recovered.Guide?.Source, recovered.Guide?.Model));
        Assert.Equal(("jev", "jev-1.16.0"), (cached.Guide?.Source, cached.Guide?.Model));
    }

    private GetReviewPageService WithGuide(FakeSindriHome home, IReviewGuideClassifier classifier) =>
        new(_h.Profiles, _store, new ReviewPageReader(_forge), new ReviewPageFactsReader(_forge, new FakeReviewEvidence(), new Status(), _h.Clock), new ReviewPageCache(new FileReviewPages(home, _h.Clock), _summaries, new Status(), _h.Clock), new FakeGitHubAccount(), classifier);
}
