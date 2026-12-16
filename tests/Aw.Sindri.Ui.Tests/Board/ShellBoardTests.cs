using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>
/// Work's board in the shell (boards spec PR 4): the nine tabs stay, G B opens Work on the board (G U is still Settings), V flips Board and List, the pages' scroller
/// stands still while the board shows, the board reads only then, and the rollback flag turns all of it off.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ShellBoardTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Shell()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(_store), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        for (var i = 0; i < 400 && shell.State != ShellState.Normal; i++)
        {
            await Task.Delay(5, Token);
        }

        return shell;
    }

    [Fact]
    public Task The_top_bar_keeps_its_nine_tabs() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        Assert.Equal(
            [PageId.Home, PageId.Projects, PageId.Workflows, PageId.Work, PageId.Context, PageId.Agents, PageId.System, PageId.Reviews, PageId.Connections],
            shell.Navigation.Select(n => n.Page));
    }, Token);

    [Fact]
    public Task G_B_opens_Work_on_the_board_and_then_reads_it() => UiThread.Run(async () =>
    {
        _server.SeedBoards(BoardSamples.Typical);
        var shell = await Shell();
        Assert.Empty(_server.BoardCallLog);   // the board is not shown yet: nothing was read

        _ = shell.PressKey("G");
        var taken = shell.PressKey("B");
        await shell.Board.CatchUp;

        Assert.Equal((true, PageId.Work, true, true, true), (taken, shell.CurrentPage, shell.Board.IsBoard, shell.IsBoardShown, shell.IsFixedPage));
        Assert.Equal(5, shell.Board.Columns.Count);
    }, Token);

    [Fact]
    public Task G_U_is_still_Settings() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        _ = shell.PressKey("G");
        _ = shell.PressKey("U");

        Assert.Equal(PageId.Settings, shell.CurrentPage);
    }, Token);

    [Fact]
    public Task V_flips_Work_between_the_board_and_the_list() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        shell.GoTo(PageId.Work);

        var first = shell.Press("V");
        var onBoard = (shell.Board.IsBoard, shell.IsFixedPage);
        var second = shell.Press("V");

        Assert.Equal((true, (true, true), true, false, false), (first, onBoard, second, shell.Board.IsBoard, shell.IsFixedPage));
    }, Token);

    [Fact]
    public Task V_does_nothing_on_another_page() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        shell.GoTo(PageId.Agents);

        _ = shell.Press("V");

        Assert.False(shell.Board.IsBoard);
    }, Token);

    [Fact]
    public Task On_the_board_the_lists_keys_do_nothing() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        _ = shell.OpenBoard();

        var taken = shell.Press("L");

        Assert.Equal((true, false), (taken, shell.Linear.IsLinear));   // L did not flip the hidden Sindri / Linear switch
    }, Token);

    [Fact]
    public Task Leaving_Work_frees_the_pages_scroller_and_coming_back_fixes_it_again() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        _ = shell.OpenBoard();

        shell.GoTo(PageId.Agents);
        var away = (shell.IsBoardShown, shell.IsFixedPage, shell.Board.IsActive);
        shell.GoTo(PageId.Work);

        Assert.Equal((false, false, false), away);
        Assert.Equal((true, true, true), (shell.IsBoardShown, shell.IsFixedPage, shell.Board.IsActive));
    }, Token);

    [Fact]
    public Task Projects_is_still_a_fixed_page() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        shell.GoTo(PageId.Projects);

        Assert.Equal((true, false), (shell.IsFixedPage, shell.IsBoardShown));
    }, Token);

    [Fact]
    public Task Connect_GitHub_for_PR_Radar_opens_the_Connections_page() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        _ = shell.OpenBoard();

        shell.Board.RequestConnect();

        Assert.Equal(PageId.Connections, shell.CurrentPage);
    }, Token);

    [Fact]
    public Task With_the_flag_off_G_B_and_V_do_nothing_and_Work_is_the_list() => UiThread.Run(async () =>
    {
        await new Preferences(_store).Update(p => p with { BoardHubEnabled = false, WorkLayout = UiPreferences.BoardLayout });
        var shell = await Shell();

        _ = shell.PressKey("G");
        var chord = shell.PressKey("B");
        shell.GoTo(PageId.Work);
        _ = shell.Press("V");

        Assert.Equal((false, false, false, false, true), (chord, shell.Board.IsEnabled, shell.Board.IsBoard, shell.IsFixedPage, shell.Board.IsList));
        Assert.Empty(_server.BoardCallLog);
    }, Token);

    [Fact]
    public Task The_remembered_board_pick_is_shown_when_Work_is_the_page_the_app_starts_on() => UiThread.Run(async () =>
    {
        _server.SeedBoards(BoardSamples.Typical);
        await new Preferences(_store).Update(p => p with { LastPage = "Work", WorkLayout = UiPreferences.BoardLayout });

        var shell = await Shell();
        for (var i = 0; i < 400 && !shell.Board.HasBoard; i++)
        {
            await Task.Delay(5, Token);   // the read the connect started
        }

        Assert.Equal((PageId.Work, true, true, true), (shell.CurrentPage, shell.IsBoardShown, shell.IsFixedPage, shell.Board.HasBoard));
    }, Token);

    [Fact]
    public void The_shortcuts_sheet_names_G_B_and_V()
    {
        var go = Labels.FixedKeys.Single(k => k.Keys.StartsWith("G then ", StringComparison.Ordinal));

        Assert.Contains(" B ", go.Keys, StringComparison.Ordinal);
        Assert.Contains("B Work on the board", go.Action, StringComparison.Ordinal);
        Assert.Contains(("V", "On Work: switch between Board and List"), Labels.FixedKeys);
    }
}
