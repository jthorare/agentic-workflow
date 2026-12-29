using Aw.Context.Core;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features;
using Aw.Sindri.Features.Search;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.LinearIssues;

namespace Aw.Sindri.Tests.Search;

/// <summary>GET /sindri/search (issue 6088): pull requests and issues from what Sindri already keeps, by words, number, key or pasted link.</summary>
[Lane(TestLane.Unit)]
public sealed class SearchServiceTests
{
    private readonly FakeReviewFacts _pulls = new FakeReviewFacts().With(Snapshot(
        Pull(12, "Retry the upload", updatedMinutesAgo: 30),
        Pull(112, "Add the audit log", updatedMinutesAgo: 5)));

    private readonly FakeLinearIssueFacts _issues = new FakeLinearIssueFacts().WithIssues(
        LinearIssueRows.Row("ENG-12", assignee: null),
        LinearIssueRows.Row("ENG-120", assignee: null, updatedMinutesAgo: 1));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReviewPull Pull(int number, string title, int updatedMinutesAgo) => new(
        "acme/app", number, title, "sam", Draft: false, KnownInstants.Epoch, KnownInstants.Epoch.AddMinutes(-updatedMinutesAgo), HeadSha: null,
        RequestedReviewers: [], Reviews: [], ReviewersRead: true, Claims: [], "https://github.com/acme/app/pull/" + number.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static ReviewFactsSnapshot Snapshot(params ReviewPull[] pulls) =>
        new(pulls, Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: []));

    private ValueTask<Result<SearchResponse>> Ask(string? query, CallerContext? caller = null)
    {
        var profile = new Approved(new LoadedProfile(new SindriProfile(1, "t", Repos: [new RepoEntry("app", "/work/app")]), ProfileHashing.Of([1]), "/profile.yaml"));
        var callers = new FixedCallerContextAccessor(caller ?? Caller(CallerClass.Human, repo: null));
        return new SearchService(_pulls, new SearchedLinearIssues(_issues), callers, profile).Handle(new SearchRequest(query), Token);
    }

    private static CallerContext Caller(CallerClass callerClass, string? repo) => new(
        callerClass, Terminal: false, "session:mcp", CommandId.From(new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1)), CorrelationId.From(new Guid(2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1)), repo is null ? null : RepoName.From(repo));

    private async Task<SearchResponse> Search(string? query)
    {
        var found = await Ask(query);
        Assert.False(found.IsError);
        return found.Value;
    }

    [Theory]
    [InlineData("12")]
    [InlineData("#12")]
    public async Task A_number_typed_whole_comes_before_a_newer_longer_one(string query)
    {
        var found = await Search(query);

        Assert.Equal([12, 112], found.PullRequests.Select(p => p.Number));
    }

    [Fact]
    public async Task An_issue_key_finds_its_issue_first()
    {
        var found = await Search("eng-12");

        Assert.Equal(["ENG-12", "ENG-120"], found.Issues.Select(i => i.Key), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_pasted_link_finds_only_what_it_points_at()
    {
        var pull = await Search("https://github.com/acme/app/pull/12/files");
        var issue = await Search("https://linear.app/acme/issue/ENG-12/retry-the-upload");

        Assert.Equal((12, "ENG-12"), (Assert.Single(pull.PullRequests).Number, Assert.Single(issue.Issues).Key));
    }

    [Theory]
    [InlineData("https://github.com/acme/app/issues/12")]
    [InlineData("https://github.com/Acme/App/issues/12/")]
    [InlineData("https://github.com/acme/app/issues/12#issuecomment-1")]
    public async Task An_issue_link_finds_the_pull_request_of_that_number(string query)
    {
        var found = await Search(query);

        Assert.Equal(12, Assert.Single(found.PullRequests).Number);
    }

    [Theory]
    [InlineData("https://github.com/acme/app/issues/1")]
    [InlineData("https://github.com/acme/app/issues/123")]
    [InlineData("https://github.com/other/app/issues/12")]
    [InlineData("https://example.com/acme/app/issues/12")]
    public async Task An_issue_link_of_another_number_or_repository_finds_no_pull_request(string query)
    {
        var found = await Search(query);

        Assert.Empty(found.PullRequests);
    }

    [Theory]
    [InlineData("audit log")]
    [InlineData("AuditLog")]
    public async Task Words_of_a_title_find_it_whatever_the_case_and_the_spaces(string query)
    {
        var found = await Search(query);

        Assert.Equal(112, Assert.Single(found.PullRequests).Number);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("au")]
    public async Task Too_little_to_go_by_is_refused_in_words_and_reads_nothing(string? query)
    {
        var found = await Ask(query);

        Assert.True(found.IsError);
        Assert.Contains("three letters or a digit", found.Error.Message, StringComparison.Ordinal);
        Assert.Equal((0, 0), (_pulls.Reads, _issues.TitleReads));
    }

    [Fact]
    public async Task A_text_over_the_limit_is_refused_with_the_limit_and_reads_nothing()
    {
        var found = await Ask(new string('a', 501));

        Assert.True(found.IsError);
        Assert.Contains("500", found.Error.Message, StringComparison.Ordinal);
        Assert.Equal((0, 0), (_pulls.Reads, _issues.TitleReads));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("elsewhere")]
    public async Task A_session_without_a_repo_of_the_profile_is_refused_not_answered_empty(string? repo)
    {
        var found = await Ask("retry", Caller(CallerClass.Session, repo));

        Assert.True(found.IsError);
        Assert.Contains("sindri repo add", found.Error.Message, StringComparison.Ordinal);
        Assert.Equal((0, 0), (_pulls.Reads, _issues.TitleReads));
    }

    [Fact]
    public async Task A_session_of_a_profile_repo_is_answered()
    {
        var session = await Ask("retry", Caller(CallerClass.Session, "app"));

        Assert.False(session.IsError);
    }

    [Fact]
    public async Task A_very_long_title_is_cut_before_anyone_fences_it()
    {
        _ = _pulls.With(Snapshot(Pull(5, "Retry " + new string('x', 1000), 1)));

        var found = await Search("retry");

        Assert.Equal(300, Assert.Single(found.PullRequests).Title.Length);
    }

    [Fact]
    public async Task No_more_than_eight_of_each_kind_answer()
    {
        _ = _pulls.With(Snapshot([.. Enumerable.Range(1, 20).Select(n => Pull(n, "Retry " + n.ToString(System.Globalization.CultureInfo.InvariantCulture), n))]));

        var found = await Search("retry");

        Assert.Equal(8, found.PullRequests.Count);
    }

    [Theory]
    [InlineData("utf-0")]
    [InlineData("notification-2")]
    public async Task Words_shaped_like_a_key_that_is_none_still_search_the_titles(string query)
    {
        _ = _issues.WithIssues(LinearIssueRows.Row("ENG-7", assignee: null) with { Title = "Fix " + query + " in the export" });

        var found = await Search(query);

        Assert.Equal("ENG-7", Assert.Single(found.Issues).Key);
        Assert.Empty(found.Failed);
    }

    [Fact]
    public async Task Only_titles_are_read_not_pages_of_whole_issues()
    {
        _ = await Search("title");

        Assert.Equal((1, 0), (_issues.TitleReads, _issues.Asked.Count));
    }

    [Fact]
    public async Task A_source_that_fails_is_named_and_the_other_still_answers()
    {
        _ = _issues.Failing(ContextErrors.SessionsDisabled.With("the store is closed"));

        var found = await Search("12");

        Assert.Equal(["issues"], found.Failed, StringComparer.Ordinal);
        Assert.Equal(2, found.PullRequests.Count);
    }

    private sealed class Approved(LoadedProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult<Result<LoadedProfile?>>(profile);
    }
}
