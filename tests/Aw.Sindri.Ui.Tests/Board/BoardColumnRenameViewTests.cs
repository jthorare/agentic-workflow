using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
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

/// <summary>Issue #6105 UI proof: a column is renamed in Board Settings.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardColumnRenameViewTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task The_picked_column_is_renamed_with_enter() => OnSettings(async (window, hub) =>
    {
        hub.DraftRenameColumn = "Backlog";
        hub.DraftColumnName = " Later ";
        Settle(window);

        Named<TextBox>(window, "SettingsColumnNameBox").RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        await Task.Yield();
        Settle(window);

        Assert.Contains("board-column brd_1|Backlog>Later", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.Contains("Later", hub.RenameColumnChoices, StringComparer.Ordinal);
        Assert.Equal(("Later", string.Empty), (hub.DraftRenameColumn, hub.ColumnError));
    });

    [Fact]
    public Task A_column_Sindri_finds_by_name_says_what_a_rename_stops() => OnSettings((window, hub) =>
    {
        var note = Named<TextBlock>(window, "SettingsColumnNoteText");
        hub.DraftRenameColumn = "Done";
        Settle(window);
        Assert.True(note.IsVisible);
        Assert.Contains("Done", note.Text, StringComparison.Ordinal);
        Assert.Contains("no automatic moves", note.Text, StringComparison.Ordinal);

        hub.DraftRenameColumn = null;
        Settle(window);
        Assert.False(note.IsVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Nothing_is_sent_without_a_new_name() => OnSettings(async (window, hub) =>
    {
        hub.DraftRenameColumn = "Backlog";
        hub.DraftColumnName = "  ";

        Assert.False(hub.CanRenameColumn);
        await hub.RenameColumnAsync(Token);
        Assert.DoesNotContain(_server.BoardCallLog, static c => c.StartsWith("board-column", StringComparison.Ordinal));
    });

    [Fact]
    public Task A_refusal_is_said_and_the_typed_name_stays() => OnSettings(async (window, hub) =>
    {
        _server.BoardWriteError = new Error("SND-CLI-002", ErrorKind.Validation, "the columns changed meanwhile; nothing was renamed");
        hub.DraftRenameColumn = "Backlog";
        hub.DraftColumnName = "Later";

        await hub.RenameColumnAsync(Token);
        Settle(window);

        Assert.Contains("the columns changed meanwhile", hub.ColumnError, StringComparison.Ordinal);
        Assert.Equal("Later", hub.DraftColumnName);
        Assert.True(Named<TextBlock>(window, "SettingsColumnErrorText").IsVisible);
    });

    private static T Named<T>(Window window, string name)
        where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private async Task OnSettings(Func<Window, BoardHubViewModel, Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardColumnRenameViewTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards([BoardSamples.Typical]);
            var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1440, Height = 860 };
            try
            {
                window.Show();
                await hub.OpenSettingsAsync(Token);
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
}
