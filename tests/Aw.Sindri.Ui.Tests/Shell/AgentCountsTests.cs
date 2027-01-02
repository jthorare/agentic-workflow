using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>The Agents tab's count and the tray line follow the status' session counts (collector spec CU-1, CA-8; U11a T5).</summary>
[Lane(TestLane.Unit)]
public sealed class AgentCountsTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { NeedsYouView = RouteAnswer.Api("needs-you", "empty") };
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Running()
    {
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _records.Write(A.Record());
        _ = shell.Run(Token);
        await ShellWait.Until(shell, () => shell.State == ShellState.Normal, Token);
        return shell;
    }

    // The follower waits and re-reads the endpoint record on the fake clock (RetryEvery), so a record that changes is only seen once the clock moves.
    private async Task AdvanceUntil(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            _clock.Advance(HealthViewModel.RetryEvery);
            await Task.Delay(10, Token);
        }

        Assert.True(condition(), "the shell never reached the state");
    }

    private static NavEntry Tab(ShellViewModel shell) => shell.Navigation.First(n => n.Page == PageId.Agents);

    private static string TabCount(ShellViewModel shell) => Tab(shell).Count;

    [Fact]
    public Task Tab_count_is_empty_before_the_first_status() => UiThread.Run(() =>
    {
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());

        Assert.Equal("", TabCount(shell));
        Assert.Equal("", shell.Agents.NavCount);
        return Task.CompletedTask;
    }, Token);

    [Fact]
    public Task Tab_count_is_status_sessions_live() => UiThread.Run(async () =>
    {
        _server.Current = A.Status() with { Sessions = new SessionCountsView(Live: 3, Asking: 1, Problems: 0) };
        var shell = await Running();
        await ShellWait.Until(shell, () => TabCount(shell).Length > 0, Token);

        Assert.Equal("3", TabCount(shell));
        Assert.Equal("3", shell.Agents.NavCount);
    }, Token);

    [Fact]
    public Task Tab_count_is_empty_when_the_status_serves_no_sessions() => UiThread.Run(async () =>
    {
        var shell = await Running();

        Assert.Equal("", TabCount(shell));
    }, Token);

    [Fact]
    public Task Tab_count_is_hidden_when_the_status_serves_zero_live_sessions() => UiThread.Run(async () =>
    {
        _server.Current = A.Status() with { Sessions = new SessionCountsView(Live: 0, Asking: 0, Problems: 0) };
        var shell = await Running();
        await ShellWait.Until(shell, () => shell.Health.Sessions is not null, Token);

        var tab = shell.Navigation.First(n => n.Page == PageId.Agents);
        Assert.Equal((string.Empty, false, string.Empty), (tab.Count, tab.HasCount, shell.Agents.NavCount));
    }, Token);

    [Fact]
    public Task Tab_count_stays_marked_stale_while_the_control_plane_is_not_running_4001() => UiThread.Run(async () =>
    {
        _server.Current = A.Status() with { Sessions = new SessionCountsView(Live: 3, Asking: 1, Problems: 0) };
        var shell = await Running();
        await ShellWait.Until(shell, () => string.Equals(TabCount(shell), "3", StringComparison.Ordinal), Token);

        _records.Remove();
        await AdvanceUntil(() => shell.State == ShellState.NotRunning);

        var tab = Tab(shell);
        Assert.Equal(("3", "3"), (tab.Count, shell.Agents.NavCount));
        Assert.Equal((true, true), (tab.IsCountStale, shell.Agents.IsNavCountStale));
        Assert.Equal(Labels.StaleCount("3"), tab.CountAccessibleName);
        Assert.Equal(Labels.StaleCountTip, tab.CountTip);
    }, Token);

    [Fact]
    public Task Tab_count_comes_back_fresh_when_serve_returns_with_the_same_counts_4001() => UiThread.Run(async () =>
    {
        _server.Current = A.Status() with { Sessions = new SessionCountsView(Live: 25, Asking: 1, Problems: 0) };
        var shell = await Running();
        await ShellWait.Until(shell, () => string.Equals(TabCount(shell), "25", StringComparison.Ordinal), Token);
        _records.Remove();
        await AdvanceUntil(() => shell.State == ShellState.NotRunning);
        var tab = Tab(shell);
        Assert.Equal(("25", true), (tab.Count, tab.IsCountStale));

        _records.Write(A.Record());
        await AdvanceUntil(() => shell.State == ShellState.Normal);

        Assert.Equal(("25", "25"), (tab.Count, shell.Agents.NavCount));
        Assert.Equal((false, false), (tab.IsCountStale, shell.Agents.IsNavCountStale));
        Assert.Equal("25", tab.CountAccessibleName);
        Assert.Null(tab.CountTip);
    }, Token);

    [Fact]
    public Task Tab_count_stays_empty_and_not_stale_when_serve_has_never_answered_4001() => UiThread.Run(async () =>
    {
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await AdvanceUntil(() => shell.State == ShellState.NotRunning);

        var tab = Tab(shell);
        Assert.Equal(("", ""), (tab.Count, shell.Agents.NavCount));
        Assert.Equal((false, false), (tab.IsCountStale, shell.Agents.IsNavCountStale));
        Assert.Null(tab.CountTip);
    }, Token);

    [Fact]
    public Task Tab_count_is_marked_stale_while_down_with_Home_as_rows_and_no_status_sessions_4001() => UiThread.Run(async () =>
    {
        var store = new InMemoryPreferencesStore();
        await new Preferences(store).Update(p => p with { HomeLayout = UiPreferences.HomeRows });
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(store), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await ShellWait.Until(shell, () => shell.State == ShellState.Normal && shell.HomeRows.Groups.Count > 0, Token);
        var tab = Tab(shell);
        Assert.Equal(("2", false), (tab.Count, tab.IsCountStale));

        _records.Remove();
        await AdvanceUntil(() => shell.State == ShellState.NotRunning);

        Assert.Equal(("2", true), (tab.Count, tab.IsCountStale));
        Assert.Equal(Labels.StaleCount("2"), tab.CountAccessibleName);
        Assert.Equal(Labels.StaleCountTip, tab.CountTip);
    }, Token);

    [Fact]
    public Task Tab_count_turns_stale_on_Normal_to_Stale_and_stays_stale_on_NotRunning_to_Unreadable_4001() => UiThread.Run(async () =>
    {
        _server.Current = A.Status() with { Sessions = new SessionCountsView(Live: 3, Asking: 1, Problems: 0) };
        var shell = await Running();
        await ShellWait.Until(shell, () => string.Equals(TabCount(shell), "3", StringComparison.Ordinal), Token);
        var tab = Tab(shell);

        _server.FailPing = true;
        _clock.Advance(ShellViewModel.StaleAfter);
        await AdvanceUntil(() => shell.State == ShellState.Stale);
        Assert.Equal(("3", true, true), (tab.Count, tab.IsCountStale, shell.Agents.IsNavCountStale));

        _records.Remove();
        await AdvanceUntil(() => shell.State == ShellState.NotRunning);
        Assert.Equal(("3", true, true), (tab.Count, tab.IsCountStale, shell.Agents.IsNavCountStale));

        _server.FailPing = false;
        _server.UnreadableStatus = true;
        _records.Write(A.Record());
        await AdvanceUntil(() => shell.State == ShellState.Unreadable);
        Assert.Equal(("3", true, true), (tab.Count, tab.IsCountStale, shell.Agents.IsNavCountStale));

        _server.UnreadableStatus = false;
        await AdvanceUntil(() => shell.State == ShellState.Normal);
        Assert.Equal(("3", false, false), (tab.Count, tab.IsCountStale, shell.Agents.IsNavCountStale));
    }, Token);

    [Fact]
    public Task A_status_that_changes_the_figures_is_said_while_the_page_is_shown_and_not_otherwise() => UiThread.Run(async () =>
    {
        _server.Current = A.Status() with { Sessions = new SessionCountsView(Live: 3, Asking: 1, Problems: 0) };
        var shell = await Running();
        await ShellWait.Until(shell, () => TabCount(shell) == "3", Token);
        var url = new Uri("http://127.0.0.1:7410/");

        shell.Health.Show(url, A.Status() with { Sessions = new SessionCountsView(Live: 4, Asking: 1, Problems: 0) });
        Assert.False(shell.Agents.Voice.IsAnnouncing);   // the page is not shown: the tab count moved, nothing is said

        shell.GoTo(PageId.Agents);
        shell.Health.Show(url, A.Status() with { Sessions = new SessionCountsView(Live: 4, Asking: 2, Problems: 0) });
        Assert.Equal(Labels.AgentsCounts(4, 2), shell.Agents.Voice.Announcement);
    }, Token);

    [Fact]
    public Task A_status_with_the_same_figures_says_nothing() => UiThread.Run(async () =>
    {
        _server.Current = A.Status() with { Sessions = new SessionCountsView(Live: 3, Asking: 1, Problems: 0) };
        var shell = await Running();
        await ShellWait.Until(shell, () => TabCount(shell) == "3", Token);
        shell.GoTo(PageId.Agents);
        var before = shell.Agents.Voice.Announcement;

        shell.Health.Show(new Uri("http://127.0.0.1:7410/"), A.Status() with { Sessions = new SessionCountsView(Live: 3, Asking: 1, Problems: 0) });

        Assert.Equal(before, shell.Agents.Voice.Announcement);
    }, Token);
}
