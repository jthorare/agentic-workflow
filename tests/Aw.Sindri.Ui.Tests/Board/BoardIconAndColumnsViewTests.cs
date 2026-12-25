using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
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

/// <summary>
/// Issue #6105 UI proof: renaming a board and setting and clearing its icon updates the top line and sidebar, and editing/reordering/adding/removing
/// columns in Board Settings keeps renamed columns' workflow badges intact.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardIconAndColumnsViewTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body, params ComposedBoardView[] boards) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardIconAndColumnsViewTests).Assembly).Dispatch(async () =>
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
    public Task A_refused_column_removal_is_said_in_view_and_the_column_is_listed_again() => OnBoard(async (window, hub) =>
    {
        window.Height = 900;
        await hub.OpenSettingsAsync(Token);
        Settle(window);
        string[] stored = [.. hub.EditableColumns.Select(static c => c.Name)];
        _server.BoardWriteError = new Error("SND-CLI-001", ErrorKind.Invalid, "Move cards out of 'In Progress' before removing it");
        hub.RemoveDraftColumn(hub.EditableColumns.Single(static c => string.Equals(c.Name, "In Progress", StringComparison.Ordinal)));
        Settle(window);

        var panel = window.GetVisualDescendants().OfType<BoardSettingsPanel>().Single();
        panel.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "SettingsSaveColumnsButton", StringComparison.Ordinal))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        var said = panel.GetVisualDescendants().OfType<TextBlock>().Single(static t => string.Equals(t.Name, "SettingsColumnsErrorText", StringComparison.Ordinal));
        Assert.Contains("Move cards out of 'In Progress'", said.Text, StringComparison.Ordinal);
        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(said));
        Assert.True(said.IsEffectivelyVisible);
        var bottom = said.TranslatePoint(new Point(0, said.Bounds.Height), window);
        Assert.InRange(bottom!.Value.Y, 0, window.ClientSize.Height);
        Assert.Equal(stored, hub.EditableColumns.Select(static c => c.Name), StringComparer.Ordinal);
    }, BoardSamples.Typical);

    [Fact]
    public Task Saving_columns_keeps_a_board_name_typed_and_not_saved() => OnBoard(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        hub.DraftName = "Platform";
        hub.EditableColumns.Single(static c => string.Equals(c.Name, "In Progress", StringComparison.Ordinal)).Name = "Building";

        await hub.SaveColumnsAsync(Token);
        Settle(window);

        Assert.Equal(("Platform", "Engineering"), (hub.DraftName, hub.BoardName));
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
    public Task Editing_columns_in_settings_persists_renames_and_keeps_workflow_badge() => OnBoard(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        hub.DraftColumn = "In Progress";
        hub.DraftTrigger = Labels.BoardTriggerEnter;
        hub.DraftWorkflowSlug = "bug-to-pr";
        hub.DraftOutcomeColumn = "In Review";
        await hub.SaveBindingAsync(Token);
        Settle(window);

        var inProgress = hub.EditableColumns.Single(c => string.Equals(c.Name, "In Progress", StringComparison.Ordinal));
        inProgress.Name = "Building";
        hub.MoveDraftColumn(inProgress, -1);
        hub.NewColumnName = "QA";
        hub.AddDraftColumn();
        var done = hub.EditableColumns.Single(c => string.Equals(c.Name, "Done", StringComparison.Ordinal));
        hub.RemoveDraftColumn(done);

        await hub.SaveColumnsAsync(Token);
        Settle(window);

        var building = hub.Columns.Single(c => string.Equals(c.Key, "Building", StringComparison.Ordinal));
        Assert.Equal("⚡ bug-to-pr", Assert.Single(building.WorkflowBadges).Label);
        Assert.Contains(hub.Columns, c => string.Equals(c.Key, "QA", StringComparison.Ordinal));
        Assert.DoesNotContain(hub.Columns, c => string.Equals(c.Key, "Done", StringComparison.Ordinal));
        Assert.Equal("Building", Assert.Single(hub.Bindings).Column);
    }, BoardSamples.Typical);
}
