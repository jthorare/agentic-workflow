using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue #6105 UI proof: renaming a board and setting and clearing its icon in Board Settings updates the top line and sidebar.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardNameAndIconViewTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body, params ComposedBoardView[] boards) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardNameAndIconViewTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(boards);
            var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1440, Height = 860 };
            try
            {
                window.Show();
                Settle(window);
                await body(window, hub);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task Setting_and_clearing_board_icon_updates_header_and_sidebar() => OnBoard(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        Settle(window);

        await hub.SetIconAsync("🚀", Token);
        Settle(window);

        var header = window.GetVisualDescendants().OfType<TextBlock>().Single(t => string.Equals(t.Name, "BoardName", StringComparison.Ordinal));
        Assert.Equal(("🚀", "🚀 Engineering", "🚀 Engineering", "🚀 Engineering"), (hub.BoardIcon, hub.BoardDisplayName, header.Text, hub.Boards[0].DisplayName));
        Assert.Contains("board-icon brd_1|🚀", _server.BoardCallLog, StringComparer.Ordinal);

        await hub.SetIconAsync(icon: null, Token);
        Settle(window);
        Assert.Equal((string.Empty, "Engineering", "Engineering", "Engineering"), (hub.BoardIcon, hub.BoardDisplayName, header.Text, hub.Boards[0].DisplayName));
    }, BoardSamples.Typical);

    [Fact]
    public Task Renaming_the_board_in_settings_updates_header_and_sidebar() => OnBoard(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        Settle(window);
        Assert.Equal("Engineering", hub.DraftName);

        hub.DraftName = "Platform";
        await hub.SaveNameAsync(Token);
        Settle(window);

        var header = window.GetVisualDescendants().OfType<TextBlock>().Single(t => string.Equals(t.Name, "BoardName", StringComparison.Ordinal));
        Assert.Equal(("Platform", "Platform", "Platform"), (hub.BoardName, header.Text, hub.Boards[0].DisplayName));
        Assert.Contains("board-name brd_1|Platform", _server.BoardCallLog, StringComparer.Ordinal);
    }, BoardSamples.Typical);

    [Fact]
    public Task A_refused_rename_says_why_under_the_name() => OnBoard(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        _server.BoardWriteError = new Error("SND-CLI-003", ErrorKind.Invalid, "Linear triage finds this board by its name, so it stays Triage");
        hub.DraftName = "Inbox";

        await hub.SaveNameAsync(Token);
        Settle(window);

        var said = window.GetVisualDescendants().OfType<TextBlock>().Single(static t => string.Equals(t.Name, "SettingsNameErrorText", StringComparison.Ordinal));
        Assert.Contains("so it stays Triage", said.Text, StringComparison.Ordinal);
        Assert.True(said.IsEffectivelyVisible);
    }, BoardSamples.Typical);

    [Fact]
    public Task The_buttons_and_Enter_save_the_name_and_the_icon() => OnBoard(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        Settle(window);
        var panel = window.GetVisualDescendants().OfType<BoardSettingsPanel>().Single();

        hub.DraftName = "Platform";
        Press(panel, "SettingsSaveNameButton");
        Settle(window);
        hub.DraftIcon = "A";
        Press(panel, "SettingsSaveIconButton");
        Settle(window);
        panel.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Content as string, "\U0001F680", StringComparison.Ordinal)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Press(panel, "SettingsClearIconButton");
        Settle(window);
        hub.DraftName = "Core";
        Enter(panel, "SettingsNameBox");
        Settle(window);
        hub.DraftIcon = "B";
        Enter(panel, "SettingsIconBox");
        Settle(window);

        Assert.Equal(
            ["board-name brd_1|Platform", "board-icon brd_1|A", "board-icon brd_1|\U0001F680", "board-icon brd_1|", "board-name brd_1|Core", "board-icon brd_1|B"],
            _server.BoardCallLog.Where(static c => c.StartsWith("board-name", StringComparison.Ordinal) || c.StartsWith("board-icon", StringComparison.Ordinal)),
            StringComparer.Ordinal);
    }, BoardSamples.Typical);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_late_answer_says_nothing_on_the_board_picked_since(bool refused) => OnBoard(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("board-name brd_1|Platform", answer.Task);
        _server.BoardWriteError = refused ? new Error("SND-CLI-003", ErrorKind.Invalid, "no") : null;
        hub.DraftName = "Platform";
        var saving = hub.SaveNameAsync(Token);

        await hub.Pick("brd_2", Token);
        await hub.OpenSettingsAsync(Token);
        answer.SetResult();
        await saving;
        Settle(window);

        Assert.Equal(("Second", string.Empty), (hub.DraftName, hub.NameError));
    }, BoardSamples.Typical, BoardSamples.Typical with { Board = BoardSamples.Typical.Board with { Id = "brd_2", Name = "Second" } });

    private static void Press(BoardSettingsPanel panel, string name) =>
        panel.GetVisualDescendants().OfType<Button>().Single(b => string.Equals(b.Name, name, StringComparison.Ordinal)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Enter(BoardSettingsPanel panel, string name) =>
        panel.GetVisualDescendants().OfType<TextBox>().Single(b => string.Equals(b.Name, name, StringComparison.Ordinal))
            .RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
}
