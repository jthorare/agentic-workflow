using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardSettingsPanelTypedWorkflowTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private const string EmptyWorkflowsJson = """{"workflows":[]}""";
    private const string OneWorkflowJson = """{"workflows":[{"slug":"old-report","name":"Old report","activeRevision":null,"latestRevision":1,"changedBy":"owner","changedAt":"2026-01-01T00:00:00Z","archived":false}]}""";

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body, params ComposedBoardView[] boards) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardSettingsPanelTypedWorkflowTests).Assembly).Dispatch(async () =>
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
    public Task Typed_name_not_in_list_is_cleared_when_list_arrives()
    {
        _server.WorkflowsAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, EmptyWorkflowsJson);
        return OnBoard(async (window, hub) =>
        {
            await hub.OpenSettingsAsync(Token);
            Settle(window);

            var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => string.Equals(b.Name, "SettingsWorkflowBox", StringComparison.Ordinal));
            box.Text = "ship-it";
            hub.CloseSettings();

            _server.WorkflowsAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, OneWorkflowJson);
            await hub.OpenSettingsAsync(Token);
            Settle(window);

            Assert.Equal(string.Empty, hub.DraftWorkflowSlug);
            Assert.Null(hub.SelectedWorkflowSlug);
            Assert.False(hub.CanSaveBinding);
        }, BoardSamples.Typical);
    }

    [Fact]
    public Task Typed_name_in_list_is_selected_when_list_arrives()
    {
        _server.WorkflowsAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, EmptyWorkflowsJson);
        return OnBoard(async (window, hub) =>
        {
            await hub.OpenSettingsAsync(Token);
            Settle(window);

            var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => string.Equals(b.Name, "SettingsWorkflowBox", StringComparison.Ordinal));
            box.Text = "old-report";
            hub.CloseSettings();

            _server.WorkflowsAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, OneWorkflowJson);
            await hub.OpenSettingsAsync(Token);
            Settle(window);

            var picker = window.GetVisualDescendants().OfType<ComboBox>().Single(b => string.Equals(b.Name, "SettingsWorkflowPicker", StringComparison.Ordinal));
            Assert.Equal("old-report", hub.SelectedWorkflowSlug);
            Assert.True(hub.CanSaveBinding);
            Assert.Equal("old-report", picker.SelectedItem);
        }, BoardSamples.Typical);
    }

    [Fact]
    public Task Typed_name_stays_in_box_when_list_is_still_empty()
    {
        _server.WorkflowsAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, EmptyWorkflowsJson);
        return OnBoard(async (window, hub) =>
        {
            await hub.OpenSettingsAsync(Token);
            Settle(window);

            var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => string.Equals(b.Name, "SettingsWorkflowBox", StringComparison.Ordinal));
            box.Text = "ship-it";
            hub.CloseSettings();

            await hub.OpenSettingsAsync(Token);
            Settle(window);

            Assert.Equal("ship-it", box.Text);
            Assert.True(hub.CanSaveBinding);
        }, BoardSamples.Typical);
    }
}
