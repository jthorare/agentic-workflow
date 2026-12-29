using Aw.Kernel.Testing;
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

    [Fact]
    public Task Coming_back_to_Home_unfolds_Needs_you() => UiThread.Run(async () =>
    {
        var shell = await Read(await Connected(UiPreferences.HomeRows));
        shell.HomeRows.Groups[0].IsCollapsed = true;

        shell.GoTo(PageId.System);
        shell.GoTo(PageId.Home);

        Assert.False(shell.HomeRows.Groups[0].IsCollapsed);
    }, Token);

    [Fact]
    public Task Sindri_stopping_and_coming_back_keeps_a_fold() => UiThread.Run(async () =>
    {
        var shell = await Read(await Connected(UiPreferences.HomeRows));
        shell.HomeRows.Groups[0].IsCollapsed = true;

        _records.Remove();
        await AdvanceUntil(() => shell.State == ShellState.NotRunning);
        _records.Write(A.Record());
        await AdvanceUntil(() => shell.State == ShellState.Normal);

        Assert.Equal((true, true), (shell.IsHomeRowsShown, shell.HomeRows.Groups[0].IsCollapsed));
    }, Token);

    // the follower reads the endpoint record again on the fake clock, so a record that changes is seen once the clock moves
    private async Task AdvanceUntil(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            _clock.Advance(HealthViewModel.RetryEvery);
            await Task.Delay(10, Token);
        }

        Assert.True(condition(), "the shell never reached the state");
    }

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

    [Theory]
    [InlineData("]", "Reviews")]
    [InlineData("[", "Agents")]
    [InlineData("4", "Work")]
    [InlineData("5", "Agents")]
    public Task Brackets_step_the_splits_round_and_a_digit_jumps_to_one(string key, string split) => UiThread.Run(async () =>
    {
        var shell = await Read(await Connected(UiPreferences.HomeRows));

        Assert.True(shell.Press(key));

        Assert.Equal(Enum.Parse<HomeSplit>(split), shell.HomeRows.Split);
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
}
