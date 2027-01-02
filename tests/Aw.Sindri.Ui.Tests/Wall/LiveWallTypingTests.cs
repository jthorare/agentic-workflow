using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Services;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Wall;
using Aw.Sindri.Ui.Views.Work;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Wall;

/// <summary>The Wall pane that has the keyboard keeps it, and every pane that stays keeps its view, when other sessions start and end (issue 7082).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class LiveWallTypingTests
{
    private const string Ready = """{"t":"ready","v":1,"host":{"socket":"s","session":"x","pane":"%0"}}""";
    private const string Screen = """{"t":"frame","seq":1,"rows":["> "],"cursor":{"x":2,"y":0},"w":60,"h":1,"alt":0,"inMode":0,"dead":0,"back":0,"hist":0}""";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task No_key_is_lost_while_a_session_starts_and_another_ends(bool grid) => OnWall(grid, static async (window, wall, connector) =>
    {
        var (typed, stays) = (CardOf(window, "s2"), CardOf(window, "s3"));
        Click(window, typed);
        await Type(window, connector, keys: 1);

        wall.SyncSessions([Session("s1"), Session("s2"), Session("s3"), Session("s4")], _url);
        await Type(window, connector, keys: 2);

        wall.SyncSessions([Session("s2"), Session("s3"), Session("s4")], _url);
        await Type(window, connector, keys: 3);

        Assert.Same(typed, CardOf(window, "s2"));
        Assert.Same(stays, CardOf(window, "s3"));
        Assert.True(typed.IsKeyboardFocusWithin);
        Assert.Equal(["claude-code/s2", "claude-code/s3", "claude-code/s4"], wall.VisiblePanes.Select(static p => p.SessionRef), StringComparer.Ordinal);
    });

    private static Task<bool> OnWall(bool grid, Func<Window, LiveWallViewModel, FakeTerminalConnector, Task> body) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(LiveWallTypingTests).Assembly).Dispatch(async () =>
        {
            var connector = new FakeTerminalConnector { Script = [Ready, Screen], StaysOpen = true };
            using var wall = new LiveWallViewModel(new FakeSindriApi(), new WallLayoutStore(new Preferences(new InMemoryPreferencesStore())), new FakeTimeProvider(A.Noon), connector, static () => "brd_1", isMac: false);
            var window = new Window { Content = new LiveWallView { DataContext = wall }, Width = 1500, Height = 800 };
            try
            {
                window.Show();
                wall.SetLayoutMode(grid);
                wall.SetShown(shown: true);
                wall.SyncSessions([Session("s1"), Session("s2"), Session("s3")], _url);
                await Until(window, () => wall.Panes.All(static p => p.Terminal.State == TerminalState.Attached), "the panes never attached");
                Settle(window);
                await body(window, wall, connector);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private static WallPaneCard CardOf(Window window, string id) =>
        window.GetVisualDescendants().OfType<WallPaneCard>().Single(c => c.IsEffectivelyVisible && c.DataContext is WallPaneCardViewModel pane && string.Equals(pane.Id, id, StringComparison.Ordinal));

    private static void Click(Window window, WallPaneCard card)
    {
        var middle = card.TranslatePoint(new Point(card.Bounds.Width / 2, card.Bounds.Height / 2), window) ?? throw new InvalidOperationException("the card is not laid out");
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        Settle(window);
    }

    // One more "a", then every "a" typed so far has reached a terminal.
    private static async Task Type(Window window, FakeTerminalConnector connector, int keys)
    {
        Settle(window);
        window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
        await Until(window, () => connector.Sent.Where(static m => m.Contains("\"a\"", StringComparison.Ordinal)).Take(keys + 1).Count() == keys, $"key {keys.ToString(System.Globalization.CultureInfo.InvariantCulture)} never reached the agent");
    }

    private static async Task Until(Window window, Func<bool> condition, string what)
    {
        for (var tries = 0; tries < 200 && !condition(); tries++)
        {
            await Task.Delay(10, Token);
            Settle(window);
        }

        Assert.True(condition(), what);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static SessionRowView Session(string id) => new(
        "claude-code/" + id,
        "claude-code",
        "Claude Code",
        id,
        IdKnown: true,
        "running",
        Asking: null,
        StateSource: "hook",
        Estimated: false,
        Repo: "agentic-workflow",
        Worktree: null,
        new SessionHostView("tmux", "tmux", SocketKind: "sindri", AttachedClients: 1, Terminal: null, Session: id, Pane: "%1", Socket: null),
        Lane: null,
        LaunchId: null,
        StartedAt: A.Noon,
        Since: A.Noon,
        new SessionFocusView("none", Possible: false, Why: null),
        Title: id,
        Pid: 2000);
}
