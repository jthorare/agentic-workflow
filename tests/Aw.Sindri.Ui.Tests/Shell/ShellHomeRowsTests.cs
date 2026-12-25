using System.Net;
using System.Text;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Home;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>Home as rows in the shell (home spec §7.1, U1): the preference picks rows or panels, and the rows are read page by page only while it asks for them.</summary>
[Lane(TestLane.Unit)]
public sealed class ShellHomeRowsTests
{
    private const string Cursor = "gh:ready:jthorare/agentic-workflow#3101";

    private readonly InMemoryEndpointRecords _records = new();
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog") };
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Connected(string? layout = null)
    {
        if (layout is not null)
        {
            await new Preferences(_store).Update(p => p with { HomeLayout = layout });
        }

        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(_store), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await ShellWait.Until(shell, () => shell.State == ShellState.Normal && _server.NeedsYouCalls > 0, Token);
        return shell;
    }

    [Fact]
    public Task A_first_run_shows_the_panels_and_never_reads_the_rows() => UiThread.Run(async () =>
    {
        var shell = await Connected();

        Assert.Equal((true, false, true), (shell.IsHomeShown, shell.IsHomeRowsShown, shell.IsPagesShown));
        Assert.Empty(_server.HomeReads);
    }, Token);

    [Fact]
    public Task The_rows_preference_shows_the_rows_in_place_of_the_panels() => UiThread.Run(async () =>
    {
        var shell = await Connected(UiPreferences.HomeRows);
        await ShellWait.Until(shell, () => shell.HomeRows.Groups.Count > 0, Token);

        Assert.Equal((false, true, false), (shell.IsHomeShown, shell.IsHomeRowsShown, shell.IsPagesShown));
        Assert.Equal(6, Assert.Single(shell.HomeRows.Groups).Rows.Count);
    }, Token);

    [Fact]
    public Task Another_page_shows_the_pages_again() => UiThread.Run(async () =>
    {
        var shell = await Connected(UiPreferences.HomeRows);

        shell.GoTo(PageId.System);

        Assert.Equal((false, false, true), (shell.IsHomeShown, shell.IsHomeRowsShown, shell.IsPagesShown));
    }, Token);

    [Fact]
    public Task A_read_follows_the_cursor_and_lists_each_row_once() => UiThread.Run(async () =>
    {
        _server.HomeFirstPage = RouteAnswer.Api("home", "after-cursor");
        _server.HomePagesAfter[Cursor] = RouteAnswer.Api("home", "fixture");

        var shell = await Connected(UiPreferences.HomeRows);
        await ShellWait.Until(shell, () => shell.HomeRows.Groups.Count > 0, Token);

        Assert.Equal([null, Cursor], _server.HomeReads.Take(2), StringComparer.Ordinal);
        Assert.Equal(6, Assert.Single(shell.HomeRows.Groups).Rows.Count);
    }, Token);

    [Fact]
    public Task The_switch_reads_the_rows_at_once_and_goes_back_to_the_panels() => UiThread.Run(async () =>
    {
        var shell = await Connected();

        await shell.ShowHomeAsRows(rows: true);
        var asRows = (shell.IsHomeShown, shell.IsHomeRowsShown, shell.HomeRows.Groups.Count);
        await shell.ShowHomeAsRows(rows: false);

        Assert.Equal((false, true, 1), asRows);
        Assert.Equal((true, false, true), (shell.IsHomeShown, shell.IsHomeRowsShown, shell.IsPagesShown));
    }, Token);

    private static async Task<ShellViewModel> Read(ShellViewModel shell)
    {
        await ShellWait.Until(shell, () => shell.HomeRows.Groups.Count > 0, Token);
        return shell;
    }

    private static readonly string[] _focusKeys = ["/", "J", "K"];
    private static readonly string[] _rowKeys = ["J", "Enter"];

    [Fact]
    public Task Slash_asks_for_the_filters_and_J_or_K_for_the_rows() => UiThread.Run(async () =>
    {
        var shell = await Read(await Connected(UiPreferences.HomeRows));
        var asked = new List<string>();
        shell.HomeRows.FiltersFocusRequested += (_, _) => asked.Add("filters");
        shell.HomeRows.RowsFocusRequested += (_, _) => asked.Add("rows");

        Assert.Equal([true, true, true], _focusKeys.Select(k => shell.Press(k)));

        Assert.Equal(["filters", "rows", "rows"], asked, StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task The_panels_row_keys_never_act_on_a_row_the_rows_page_hides() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        await ShellWait.Until(shell, () => shell.NeedsYou.Rows.Count > 0, Token);
        Assert.True(shell.Press("J"));
        var selected = shell.NeedsYou.SelectedId;
        Assert.NotNull(selected);

        await shell.ShowHomeAsRows(rows: true);

        Assert.Equal([true, true], _rowKeys.Select(k => shell.Press(k)));
        Assert.Equal((selected, false), (shell.NeedsYou.SelectedId, shell.IsSheetShown));
    }, Token);

    [Fact]
    public Task A_filter_leaves_the_top_bars_counts_alone() => UiThread.Run(async () =>
    {
        var shell = await Read(await Connected(UiPreferences.HomeRows));

        shell.HomeRows.Filters[0].Pick("demo");
        await shell.ShowHomeAsRows(rows: false);
        await shell.ShowHomeAsRows(rows: true);

        Assert.True(shell.HomeRows.IsFiltered);
        Assert.Equal("6", shell.Navigation.First(n => n.Page == PageId.Home).Count);
    }, Token);

    [Fact]
    public Task An_older_overlapping_read_that_answers_last_drops_its_answer() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = 0;
        _server.HomeFirstPage = RouteAnswer.Api("home", "fixture");
        _server.BeforeHome = asked =>
        {
            if (Interlocked.Increment(ref reads) == 1)
            {
                _ = firstStarted.TrySetResult();
                return releaseFirst.Task;
            }

            return Task.CompletedTask;
        };

        var first = shell.ShowHomeAsRows(rows: true);
        await firstStarted.Task.WaitAsync(Token);

        _server.HomeFirstPage = RouteAnswer.Api("home", "after-cursor");
        _server.HomePagesAfter[Cursor] = RouteAnswer.Api("home", "empty");
        await shell.Health.RefreshViews(shell.Health.ApiUrl()!, Token);
        Assert.Equal(2, Assert.Single(shell.HomeRows.Groups).Rows.Count);

        releaseFirst.SetResult();
        await first;

        Assert.Equal(2, Assert.Single(shell.HomeRows.Groups).Rows.Count);
    }, Token);

    [Fact]
    public Task Turning_rows_off_drops_an_in_flight_read() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.BeforeHome = asked =>
        {
            _ = started.TrySetResult();
            return release.Task;
        };

        var pending = shell.ShowHomeAsRows(rows: true);
        await started.Task.WaitAsync(Token);
        await shell.ShowHomeAsRows(rows: false);
        release.SetResult();
        await pending;

        Assert.False(shell.HomeRows.IsLoaded);
        Assert.Empty(shell.HomeRows.Groups);
    }, Token);

    [Fact]
    public Task Reaching_the_page_cap_with_a_cursor_left_shows_the_truncation_line() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        var page = RouteAnswer.Api("home", "after-cursor");
        _server.HomeFirstPage = page;
        _server.HomePagesAfter[Cursor] = page;

        await shell.ShowHomeAsRows(rows: true);

        Assert.Equal(40, _server.HomeReads.Count);
        Assert.NotNull(shell.HomeRows.TruncatedLine);
        Assert.Contains("2 rows", shell.HomeRows.TruncatedLine, StringComparison.Ordinal);

        _server.HomeFirstPage = RouteAnswer.Api("home", "fixture");
        await shell.Health.RefreshViews(shell.Health.ApiUrl()!, Token);

        Assert.Null(shell.HomeRows.TruncatedLine);
    }, Token);

    [Fact]
    public Task A_failed_first_read_shows_a_failed_line_and_Retry_loads_the_rows() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        Assert.True(shell.HomeRows.IsLoading);
        Assert.False(shell.HomeRows.HasReadError);
        _server.HomeFirstPage = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "Views behind");

        await shell.ShowHomeAsRows(rows: true);

        Assert.False(shell.HomeRows.IsLoading);
        Assert.True(shell.HomeRows.HasReadError);
        Assert.NotNull(shell.HomeRows.FailedLine);
        Assert.Contains("Couldn't read Home", shell.HomeRows.FailedLine, StringComparison.Ordinal);
        Assert.Contains("Views behind", shell.HomeRows.FailedLine, StringComparison.Ordinal);
        Assert.Empty(shell.HomeRows.Groups);
        Assert.Null(shell.HomeRows.EmptyLine);

        _server.HomeFirstPage = RouteAnswer.Api("home", "fixture");
        shell.HomeRows.RequestRetry();
        await ShellWait.Until(shell, () => shell.HomeRows.IsLoaded, Token);

        Assert.False(shell.HomeRows.HasReadError);
        Assert.Null(shell.HomeRows.FailedLine);
        Assert.Equal(6, Assert.Single(shell.HomeRows.Groups).Rows.Count);
    }, Token);

    [Fact]
    public Task A_failed_refresh_keeps_the_old_rows_and_shows_a_refresh_error_until_the_next_read_succeeds() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        await shell.ShowHomeAsRows(rows: true);
        Assert.Equal(6, Assert.Single(shell.HomeRows.Groups).Rows.Count);

        _server.HomeFirstPage = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "Views behind");
        await shell.Health.RefreshViews(shell.Health.ApiUrl()!, Token);

        Assert.True(shell.HomeRows.IsLoaded);
        Assert.False(shell.HomeRows.HasReadError);
        Assert.True(shell.HomeRows.HasRefreshError);
        Assert.NotNull(shell.HomeRows.RefreshFailedLine);
        Assert.Contains("Couldn't refresh Home", shell.HomeRows.RefreshFailedLine, StringComparison.Ordinal);
        Assert.Equal(6, Assert.Single(shell.HomeRows.Groups).Rows.Count);

        _server.HomeFirstPage = RouteAnswer.Api("home", "fixture");
        shell.HomeRows.RequestRetry();
        await ShellWait.Until(shell, () => !shell.HomeRows.HasRefreshError, Token);

        Assert.Null(shell.HomeRows.RefreshFailedLine);
    }, Token);

    // A page of one minion row, with this cursor.
    private static RouteAnswer MinionPage(string? cursor) => new(
        HttpStatusCode.OK,
        Encoding.UTF8.GetString(AwJson.Serialize(HomePages.Of(HomePages.Row("lane:a") with { Channel = "minion" }) with { Cursor = cursor }, SindriApiClient.Json)));

    [Fact]
    public Task A_failed_minion_read_keeps_its_rows_and_says_why() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        _server.HomeMinionFirstPage = MinionPage(cursor: null);
        await shell.ShowHomeAsRows(rows: true);

        _server.HomeMinionFirstPage = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "Views behind");
        await shell.Health.RefreshViews(shell.Health.ApiUrl()!, Token);

        Assert.Contains(shell.HomeRows.Tabs, static t => t.Split == HomeSplit.Minion && t.Count == 1);
        Assert.Contains("Views behind", shell.HomeRows.RefreshFailedLine, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task The_minion_queue_stops_at_the_page_cap_too() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        _server.HomeMinionFirstPage = MinionPage("more");

        await shell.ShowHomeAsRows(rows: true);
        shell.HomeRows.Select(HomeSplit.Minion);

        Assert.Equal(40, _server.HomeMinionReads.Count);
        Assert.NotNull(shell.HomeRows.TruncatedLine);
    }, Token);

    [Fact]
    public Task A_read_overtaken_while_it_reads_the_minion_queue_drops_its_answer() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = 0;
        _server.BeforeHomeMinion = asked =>
        {
            if (Interlocked.Increment(ref reads) == 1)
            {
                _ = started.TrySetResult();
                return release.Task;
            }

            return Task.CompletedTask;
        };

        var first = shell.ShowHomeAsRows(rows: true);
        await started.Task.WaitAsync(Token);
        _server.HomeFirstPage = RouteAnswer.Api("home", "empty");
        await shell.Health.RefreshViews(shell.Health.ApiUrl()!, Token);
        release.SetResult();
        await first;

        Assert.Empty(Assert.Single(shell.HomeRows.Groups).Rows);
    }, Token);
}
