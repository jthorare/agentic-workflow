using Avalonia.Controls;
using Avalonia.Headless;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>
/// Issue #6105 menu-bar add-card proof: the tray offers "Add card…" while connected, raises <see cref="ITray.AddCardRequested"/>,
/// brings the window forward and navigates to <see cref="DeepLink.BoardAddCard"/>, which opens Work on the board with the inline add-card box ready.
/// </summary>
[Collection(HeadlessWindows.Name)]
public sealed class MenuBarAddCardTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static NeedsYouFeed Feed(params NeedsYouEntry[] rows) => new(rows, "") { Counts = new HomeCounts(Running: 1, WithYou: 0, Queued: 0) };

    [Fact, Trait("Lane", "unit")]
    public void Attention_summary_includes_add_card_when_connected_and_omits_it_when_down()
    {
        var connected = AttentionSummary.For(Feed(), ShellState.Normal, A.Noon).Tray;
        var down = AttentionSummary.For(Feed(), ShellState.NotRunning, A.Noon).Tray;
        var stale = AttentionSummary.For(Feed(), ShellState.Stale, A.Noon).Tray;

        Assert.Equal(Labels.TrayAddCard, connected.AddCardLabel);
        Assert.Equal(string.Empty, down.AddCardLabel);
        Assert.Equal(string.Empty, stale.AddCardLabel);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Avalonia_tray_shows_add_card_and_raises_AddCardRequested()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MenuBarAddCardTests).Assembly).Dispatch(() =>
        {
            var tray = new AvaloniaTray();
            var (opened, addCard, quit) = (0, 0, 0);
            tray.OpenRequested += (_, _) => opened++;
            tray.AddCardRequested += (_, _) => addCard++;
            tray.QuitRequested += (_, _) => quit++;

            tray.Show(new TrayView(TrayState.Neutral, Labels.TrayRunning, Labels.TrayOpen, Labels.TrayQuit)
            {
                AddCardLabel = Labels.TrayAddCard,
                RunningLabel = "Running: 1",
            });

            List<NativeMenuItem> items = [.. tray.Menu!.Items.OfType<NativeMenuItem>().Where(static i => i is not NativeMenuItemSeparator)];
            Assert.Equal(["Open Sindri", "Add card…", "Running: 1", "Quit"], items.Select(static i => i.Header), StringComparer.Ordinal);
            items[1].Command!.Execute(parameter: null);
            Assert.Equal((0, 1, 0), (opened, addCard, quit));
            return true;
        }, Token);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task App_lifetime_brings_window_forward_and_navigates_to_board_add_card_on_tray_pick()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MenuBarAddCardTests).Assembly).Dispatch(() =>
        {
            var window = new Window { Width = 300, Height = 200 };
            var tray = new FakeTray();
            var navigated = new List<DeepLink>();
            using var lifetime = new AppLifetime(window, tray, navigated.Add, () => { }, () => Task.CompletedTask, new FakeTimeProvider(A.Noon));
            window.Show();
            window.Hide();

            tray.ClickAddCard();

            Assert.True(window.IsVisible);
            Assert.Equal([DeepLink.BoardAddCard], navigated);
            window.Close();
            return true;
        }, Token);
    }

    [Fact, Trait("Lane", "unit")]
    public Task Navigating_to_board_add_card_opens_work_board_and_starts_inline_add_card() => UiThread.Run(async () =>
    {
        var records = new InMemoryEndpointRecords();
        records.Write(A.Record());
        var server = new FakeSindriApi { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };
        server.SeedBoards(BoardSamples.Typical);
        var shell = new ShellViewModel(records, server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        for (var i = 0; i < 400 && shell.State != ShellState.Normal; i++)
        {
            await Task.Delay(5, Token);
        }

        shell.Navigate(DeepLink.BoardAddCard);
        await shell.Board.CatchUp;

        Assert.Equal((PageId.Work, true, true), (shell.CurrentPage, shell.Board.IsBoard, shell.IsBoardShown));
        var first = shell.Board.Columns.Single(static c => string.Equals(c.Key, "Backlog", StringComparison.Ordinal));
        Assert.True(first.IsAddingCard);
    }, Token);
}
