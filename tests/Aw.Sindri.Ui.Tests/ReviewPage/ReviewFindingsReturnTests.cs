using System.Globalization;
using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>Coming back to a pull request whose review runs: the server's answer says so, and the page watches that run again (issue 6742).</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewFindingsReturnTests
{
    private const string Running = "The review is running.";

    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);
    private readonly FakeSindriApi _server = new()
    {
        Catalog = RouteAnswer.Api("commands", "catalog"),
        NeedsYouView = RouteAnswer.Api("needs-you", "empty"),
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The shell on the review page of a pull request whose review runs.
    private async Task<ShellViewModel> OnRunningReview()
    {
        var shell = await OnReviewLink();
        await ShellWait.Until(shell, () => shell.ReviewPage.State == ReviewPageState.Ready, Token);
        Assert.False(shell.ReviewPage.Findings.CanReview);
        return shell;
    }

    // The shell just after the link to that pull request's review page.
    private async Task<ShellViewModel> OnReviewLink()
    {
        ReviewFindingsRun.Serve(_server, "running");
        _server.WorkflowAnswers["pr-review"] = RouteAnswer.Api("workflows-slug", "found");
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await ShellWait.Until(shell, () => shell.State == ShellState.Normal, Token);
        shell.Navigate(DeepLink.ForReview("acme/api", 2071));
        return shell;
    }

    // Keeps the path and query of the last call, and answers that nothing is there.
    private sealed class Address : HttpMessageHandler
    {
        public string? Asked { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked = request.RequestUri?.PathAndQuery;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    [Theory]
    [InlineData(nameof(PageId.Home))]
    [InlineData(nameof(PageId.Settings))]
    public Task Coming_back_to_a_running_review_watches_it_and_the_button_stays_off(string away) => UiThread.Run(async () =>
    {
        var shell = await OnRunningReview();
        var findings = shell.ReviewPage.Findings;
        shell.GoTo(Enum.Parse<PageId>(away));

        shell.GoTo(PageId.Reviews);

        Assert.False(findings.CanReview);
        _ = findings.Review(Token);
        Assert.Empty(_server.StartedWorkflows);
        Succeed();
        _clock.Advance(TimeSpan.FromSeconds(2));
        await findings.Work;
        AssertShowsTheFinding(shell);
    }, Token);

    [Theory]
    [InlineData(nameof(PageId.Home))]
    [InlineData(nameof(PageId.Settings))]
    public Task Coming_back_after_the_review_ended_shows_its_findings(string away) => UiThread.Run(async () =>
    {
        var shell = await OnRunningReview();
        var findings = shell.ReviewPage.Findings;
        shell.GoTo(Enum.Parse<PageId>(away));
        Succeed();   // the run ends while the page is away: no time passes here, so no poll of an old watch can see it

        shell.GoTo(PageId.Reviews);
        Assert.True(findings.Work.IsCompleted, "the watch of before is still under way");   // the fake answers at once

        AssertShowsTheFinding(shell);
    }, Token);

    private void Succeed() =>
        ReviewFindingsRun.Serve(_server, "succeeded", findings: ReviewFindingsRun.Finding("src/Api/A/A.Core/X.cs", 12, "issue", "Off by one."));

    private static void AssertShowsTheFinding(ShellViewModel shell)
    {
        var findings = shell.ReviewPage.Findings;
        Assert.Equal((true, false), (findings.CanReview, findings.Status.StartsWith(Running, StringComparison.Ordinal)));
        Assert.Contains(shell.ReviewPage.Diff.Rows, static r => r is ReviewDiffFindingRow);
    }

    [Theory]
    [InlineData(nameof(PageId.Home))]
    [InlineData(nameof(PageId.Settings))]
    public Task A_failed_read_on_the_way_back_leaves_the_button_on_and_says_nothing(string away) => UiThread.Run(async () =>
    {
        var shell = await OnRunningReview();
        var findings = shell.ReviewPage.Findings;
        shell.GoTo(Enum.Parse<PageId>(away));
        _server.WorkflowRunsAnswers["pr-review"] = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-REVIEW-503", "github can't be reached");

        shell.GoTo(PageId.Reviews);
        Assert.True(findings.Work.IsCompleted, "the watch of before is still under way");   // the fake answers at once

        Assert.Equal((true, string.Empty), (findings.CanReview, findings.Status));
    }, Token);

    [Theory]
    [InlineData(nameof(PageId.Home))]
    [InlineData(nameof(PageId.Settings))]
    public Task Coming_back_to_a_page_that_was_still_loading_reads_it(string away) => UiThread.Run(async () =>
    {
        _server.ReviewPageGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var shell = await OnReviewLink();
        shell.GoTo(Enum.Parse<PageId>(away));
        _server.ReviewPageGate = null;

        shell.GoTo(PageId.Reviews);

        await ShellWait.Until(shell, () => shell.ReviewPage.State == ReviewPageState.Ready, Token);
    }, Token);

    [Fact]
    public async Task While_the_running_review_cant_be_read_the_button_stays_off()
    {
        var fixture = new ReviewPageFixture();
        ReviewFindingsRun.Serve(fixture.Server, "running");
        fixture.Server.WorkflowRunAnswers[ReviewFindingsRun.Id] = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-REVIEW-503", "github can't be reached");

        var page = await fixture.Opened(Token);

        Assert.Equal((false, "The review couldn't be read. Trying again."), (page.Findings.CanReview, page.Findings.Status));
        ReviewFindingsRun.Serve(fixture.Server, "succeeded", findings: ReviewFindingsRun.Finding("src/Api/A/A.Core/X.cs", 12, "issue", "Off by one."));
        fixture.Clock.Advance(TimeSpan.FromSeconds(2));
        await page.Findings.Work;
        Assert.True(page.Findings.CanReview);
        Assert.Contains(page.Diff.Rows, static r => r is ReviewDiffFindingRow);
    }

    [Fact]
    public async Task The_unfinished_runs_are_asked_for_by_their_status()
    {
        using var handler = new Address();
        using var http = new HttpClient(handler);
        var client = new SindriApiClient(http, new InMemoryHumanToken("tok-1"), TimeProvider.System);

        _ = await client.WorkflowRunsGoing(new Uri("http://127.0.0.1:7410/"), "pr-review", Token);

        Assert.Equal("/sindri/workflows/pr-review/runs?status=running", handler.Asked);
    }

    [Fact]
    public async Task A_running_review_is_found_behind_many_newer_ended_runs()
    {
        var fixture = new ReviewPageFixture();
        ReviewFindingsRun.Serve(fixture.Server, "running");
        var runs = string.Join(',', Enumerable.Range(2, 12).Reverse().Select(static n => Row(n, "succeeded")).Append(Row(1, "running")));
        fixture.Server.WorkflowRunsAnswers["pr-review"] = new RouteAnswer(HttpStatusCode.OK, $$"""{"slug":"pr-review","runs":[{{runs}}]}""");

        var page = await fixture.Opened(Token);

        Assert.False(page.Findings.CanReview);
        Assert.StartsWith(Running, page.Findings.Status, StringComparison.Ordinal);
    }

    // A row of the runs list; only run 1 has a run to read, as the others are of other pull requests.
    private static string Row(int occurrence, string status) =>
        $$"""{"id":"pr-review@1:{{occurrence.ToString(CultureInfo.InvariantCulture)}}","revision":1,"status":"{{status}}","trigger":"manual","startedAt":"2026-01-01T00:00:00Z","endedAt":null,"error":null}""";

    [Theory]
    [InlineData(nameof(PageId.Home))]
    [InlineData(nameof(PageId.Settings))]
    public Task Leaving_the_review_page_ends_the_watch(string away) => UiThread.Run(async () =>
    {
        var shell = await OnRunningReview();
        var findings = shell.ReviewPage.Findings;

        shell.GoTo(Enum.Parse<PageId>(away));

        ReviewFindingsRun.Serve(_server, "succeeded");
        _clock.Advance(TimeSpan.FromSeconds(2));
        await findings.Work;
        Assert.StartsWith(Running, findings.Status, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public async Task A_newer_read_of_the_page_finds_a_review_that_was_started_meanwhile()
    {
        var fixture = new ReviewPageFixture();
        ReviewFindingsRun.Serve(fixture.Server, "succeeded", findings: ReviewFindingsRun.Finding("src/Api/A/A.Core/X.cs", 12, "issue", "Off by one."));
        var page = await fixture.Opened(Token);
        await page.Findings.Work;
        ReviewFindingsRun.Serve(fixture.Server, "running");

        await page.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, ReviewPageFixture.Number, Token);

        Assert.False(page.Findings.CanReview);
        Assert.StartsWith(Running, page.Findings.Status, StringComparison.Ordinal);
        Assert.DoesNotContain(page.Diff.Rows, static r => r is ReviewDiffFindingRow);
    }
}
