using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Reviews;

/// <summary>The Reviews tab in the shell (review page spec §3, §6.1, §16 pick 5): the eighth tab, G V, the deep link, the badge and Home's line.</summary>
[Lane(TestLane.Unit)]
public sealed class ShellReviewsTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Shell()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await ShellWait.Until(shell, () => shell.State == ShellState.Normal, Token);
        return shell;
    }

    private static NavEntry Tab(ShellViewModel shell) => shell.Navigation.Single(n => n.Page == PageId.Reviews);

    [Fact]
    public Task Reviews_is_the_eighth_tab_after_System() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        Assert.Equal(
            [PageId.Home, PageId.Projects, PageId.Workflows, PageId.Work, PageId.Context, PageId.Agents, PageId.System, PageId.Reviews, PageId.Connections],   // Connections (PR 18a) comes after Reviews, Workflows (PR 17) sits third, so Reviews is the eighth
            shell.Navigation.Select(n => n.Page));
        Assert.Equal(("Reviews", "V"), (Tab(shell).Label, Tab(shell).Key));
    }, Token);

    [Fact]
    public Task G_V_opens_Reviews_and_reads_the_list() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        _ = shell.PressKey("G");
        Assert.True(shell.PressKey("V"));

        Assert.True(shell.IsReviews);
        await ShellWait.Until(shell, () => !shell.Reviews.IsLoading, Token);
        Assert.Equal(2, shell.Reviews.Groups.Count);
    }, Token);

    [Fact]
    public Task An_open_page_shows_the_new_CI_after_the_servers_signal_and_no_other_event() => UiThread.Run(async () =>
    {
        _server.ReviewsAnswer = WithFirstCi("running");
        var shell = await Shell();
        shell.GoTo(PageId.Reviews);
        await ShellWait.Until(shell, () => !shell.Reviews.IsLoading, Token);
        Assert.Equal("running", shell.Reviews.Groups[0].Sections[0].Rows[0].Ci);

        _server.ReviewsAnswer = WithFirstCi("pass");
        _server.Push(A.Event(58, "review.ci.changed"));

        await ShellWait.Until(shell, () => string.Equals(shell.Reviews.Groups[0].Sections[0].Rows[0].Ci, "passing", StringComparison.Ordinal), Token);
    }, Token);

    private static RouteAnswer WithFirstCi(string ci)
    {
        var list = ReviewsFixture.Golden("some");
        list["groups"]![0]!["sections"]![0]!["rows"]![0]!["ci"] = ci;   // why: the golden's shape
        return new RouteAnswer(System.Net.HttpStatusCode.OK, list.ToJsonString());
    }

    [Fact]
    public Task Connect_GitHub_lands_on_the_Connections_page() => UiThread.Run(async () =>
    {
        _server.ReviewsAnswer = RouteAnswer.Api("reviews", "connect-github");
        var shell = await Shell();
        await ShellWait.Until(shell, () => shell.Reviews.IsConnect, Token);

        shell.Reviews.PressConnect();

        Assert.Equal(PageId.Connections, shell.CurrentPage);
    }, Token);

    [Fact]
    public Task Sign_in_again_opens_the_github_work_sheet() => UiThread.Run(async () =>
    {
        _ = _server.SeedConnection(FakeSindriApi.ConnectionRow("github:work"));
        _server.ReviewsAnswer = RouteAnswer.Api("reviews", "sign-in-again");
        var shell = await Shell();
        await ShellWait.Until(shell, () => shell.Reviews.IsConnect, Token);

        shell.Reviews.PressConnect();

        Assert.Equal((PageId.Connections, true, "github:work"), (shell.CurrentPage, shell.IsConnectionSheet, shell.SheetSubject));
        await ShellWait.Until(shell, () => shell.ConnectionSheet.Phase is not (FramePhase.Empty or FramePhase.Loading), Token);
        Assert.Equal(FramePhase.Shown, shell.ConnectionSheet.Phase);   // a sheet that opens and then errors must not pass
    }, Token);

    [Fact]
    public void The_reviews_deep_link_parses_and_prints_back()
    {
        Assert.True(DeepLink.TryParse("reviews", out var link));
        Assert.Equal((DeepLinkKind.Reviews, "reviews"), (link.Kind, link.ToString()));
    }

    [Fact]
    public Task The_badge_and_Homes_line_show_the_waiting_count_from_any_page() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        await ShellWait.Until(shell, () => Tab(shell).Count.Length > 0, Token);

        Assert.True(shell.IsHome);
        Assert.Equal(("2", "Reviews, 2 waiting on you"), (Tab(shell).Count, Tab(shell).AccessibleName));
        Assert.Equal("2 PRs waiting on you", shell.ReviewsWaitingLine);
    }, Token);

    [Fact]
    public Task Nothing_waiting_hides_the_badge_and_Homes_line() => UiThread.Run(async () =>
    {
        _server.ReviewsAnswer = RouteAnswer.Api("reviews", "empty");
        var shell = await Shell();

        await ShellWait.Until(shell, () => !shell.Reviews.IsLoading, Token);

        Assert.Equal((string.Empty, "Reviews"), (Tab(shell).Count, Tab(shell).AccessibleName));
        Assert.Null(shell.ReviewsWaitingLine);
    }, Token);

    [Fact]
    public Task One_waiting_reads_singular() => UiThread.Run(async () =>
    {
        var list = ReviewsFixture.Golden("some");
        list["waitingCount"] = 1;
        _server.ReviewsAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, list.ToJsonString());
        var shell = await Shell();

        await ShellWait.Until(shell, () => Tab(shell).Count.Length > 0, Token);

        Assert.Equal(("1 PR waiting on you", "Reviews, 1 waiting on you"), (shell.ReviewsWaitingLine, Tab(shell).AccessibleName));
    }, Token);

    [Fact]
    public Task Switching_away_from_an_open_review_hides_the_review_overlay_and_cancels_its_inflight_read() => UiThread.Run(async () =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.ReviewPageGate = gate;
        var shell = await Shell();
        var changed = new List<string?>();
        shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.True(DeepLink.TryParse("reviews/acme/api/2071", out var link));
        shell.Navigate(link);
        Assert.True(shell.IsReviewPageShown);
        Assert.Equal(ViewModels.Reviews.ReviewPageState.Loading, shell.ReviewPage.State);

        changed.Clear();
        shell.GoTo(PageId.Work);

        Assert.False(shell.IsReviewPageShown);
        Assert.True(shell.IsPagesShown);
        Assert.Contains(nameof(ShellViewModel.IsReviewPageShown), changed, StringComparer.Ordinal);

        _ = gate.TrySetResult();
        await Task.Yield();
        Assert.Equal(ViewModels.Reviews.ReviewPageState.Loading, shell.ReviewPage.State);
    }, Token);
}
