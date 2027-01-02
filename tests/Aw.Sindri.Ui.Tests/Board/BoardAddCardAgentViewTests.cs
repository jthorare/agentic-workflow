using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Styling;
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

/// <summary>The drawn list of agents under "Add and start" (issue 7014).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardAddCardAgentViewTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task The_list_stands_under_the_button_with_the_whole_name_and_its_pick_starts() => OnBoard(async window =>
    {
        _server.BoardAgents = new BoardAgentsView([new("antigravity", "Antigravity", Missing: "not installed"), new("claude-code", "Claude Code", Picked: true), new("codex", "Codex")]);
        Press(window, "+ Add card");
        Settle(window);
        Frames(window, "add-card-agent");

        var list = Agents(window);
        var button = Button(window, "Add and start");
        Assert.Equal("Claude Code", (list.SelectedItem as RailAgentChoice)?.Label);
        Assert.InRange(list.TranslatePoint(default, window)!.Value.Y - button.TranslatePoint(new Point(0, button.Bounds.Height), window)!.Value.Y, 0, 12);
        var name = list.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.IsEffectivelyVisible && string.Equals(t.Text, "Claude Code", StringComparison.Ordinal));
        Assert.False(name.TextLayout.TextLines[0].HasCollapsed, "the agent's name is cut");

        list.IsDropDownOpen = true;
        Settle(window);
        Frames(window, "add-card-agent-open");
        list.IsDropDownOpen = false;
        list.SelectedIndex = 2;
        Settle(window);
        Frames(window, "add-card-agent-codex");
        window.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Name, "BoardAddCardBox", StringComparison.Ordinal)).Text = "Plan the route";
        Press(window, "Add and start");
        for (var tries = 0; tries < 100 && _server.Woken.Count == 0; tries++)
        {
            await Task.Delay(20, Token);
            Settle(window);
        }

        Assert.Equal("codex", Assert.Single(_server.Woken).Provider);
    });

    [Fact]
    public Task Without_the_list_the_form_shows_only_its_button() => OnBoard(window =>
    {
        Press(window, "+ Add card");
        Settle(window);
        FrameFile.Save(window, "add-card-no-list");

        Assert.True(Button(window, "Add and start").IsEffectivelyVisible);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<ComboBox>(), static b => b.IsEffectivelyVisible && string.Equals(b.Name, "BoardAddCardAgent", StringComparison.Ordinal));
        return Task.CompletedTask;
    });

    // the frame in the dark theme, then in the light one
    private static void Frames(Window window, string name)
    {
        FrameFile.Save(window, name);
        window.RequestedThemeVariant = ThemeVariant.Light;
        Settle(window);
        FrameFile.Save(window, name + "-light");
        window.RequestedThemeVariant = ThemeVariant.Dark;
        Settle(window);
    }

    private static ComboBox Agents(Window window) =>
        window.GetVisualDescendants().OfType<ComboBox>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Name, "BoardAddCardAgent", StringComparison.Ordinal));

    private static Button Button(Window window, string text) =>
        window.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && string.Equals(b.Content as string, text, StringComparison.Ordinal));

    private static void Press(Window window, string text) => Button(window, text).RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));

    private async Task OnBoard(Func<Window, Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardAddCardAgentViewTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "To Do", "Plan the route")], [], leftBehind: 0, BoardSamples.Github));
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1400, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                await body(window);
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
}
