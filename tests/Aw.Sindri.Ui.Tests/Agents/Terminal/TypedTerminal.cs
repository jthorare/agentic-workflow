using Avalonia.Controls;
using Avalonia.Threading;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Mate;
using Aw.Sindri.Ui.ViewModels.Wall;
using Aw.Sindri.Ui.Views.Agents;
using Aw.Sindri.Ui.Views.Board;
using Aw.Sindri.Ui.Views.Mate;
using Aw.Sindri.Ui.Views.Work;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>One of the four views that type into an agent's terminal, attached and holding the keys in a real window, so one test runs over all of them.</summary>
internal sealed class TypedTerminal : IDisposable
{
    /// <summary>The four views: the card's panel, the Agents page's terminal view, the Mate's drawer and a pane of the Wall.</summary>
    internal static readonly string[] All = ["card", "agents", "mate", "wall"];

    private const string Ready = """{"t":"ready","v":1,"host":{"socket":"s","session":"x","pane":"%0"}}""";
    private const string Screen = """{"t":"frame","seq":1,"rows":["> "],"cursor":{"x":2,"y":0},"w":60,"h":1,"alt":0,"inMode":0,"dead":0,"back":0,"hist":0}""";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly IDisposable? _model;

    private TypedTerminal(Control view, Func<IReadOnlyList<string>> sent, IDisposable? model = null)
    {
        (Sent, _model) = (sent, model);
        Around = new Border { Child = view };
        Window = new Window { Content = Around, Width = 900, Height = 720 };
        Window.Show();
        Settle(Window);
    }

    internal Window Window { get; }

    /// <summary>What stands around the terminal, as a page does: a key that bubbles up to it could run a shortcut of the page.</summary>
    internal Border Around { get; }

    /// <summary>Every message that went to the agent's terminal, in order.</summary>
    internal Func<IReadOnlyList<string>> Sent { get; }

    public void Dispose()
    {
        Window.Close();
        Dispatcher.UIThread.RunJobs();
        _model?.Dispose();
    }

    internal static Task<TypedTerminal> Open(string name, CancellationToken cancellationToken) => name switch
    {
        "card" => Card(cancellationToken),
        "agents" => Agents(),
        "mate" => Mate(cancellationToken),
        "wall" => Wall(cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "no such terminal"),
    };

    internal static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static FakeTerminalConnector Connector() => new() { Script = [Ready, Screen], StaysOpen = true };

    private static async Task<TypedTerminal> Card(CancellationToken cancellationToken)
    {
        var (server, connector) = (new FakeSindriApi(), Connector());
        server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_live", "In Progress", "Trip planner dates", sessions: 1)], [], leftBehind: 0, BoardSamples.Github));
        var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), connector);
        await hub.Refresh(_url, cancellationToken);
        var panel = new BoardCardDetailPanel { DataContext = hub };
        var pane = new TypedTerminal(panel, () => connector.Sent, hub);
        hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single());
        await pane.Attached(hub.DetailTerminal, cancellationToken);
        _ = panel.ChatTerminal.Focus();
        hub.DetailTerminal.ClickPane();
        Settle(pane.Window);
        return pane;
    }

    private static Task<TypedTerminal> Agents()
    {
        var fixture = new TerminalFixture().Attached(TerminalFixture.Lane());
        var view = new TerminalView { DataContext = fixture.View };
        var sent = new List<string>();
        view.PaneKeyPressed += (_, e) => sent.AddRange(TerminalSocketMessages.FromKey(e.Name, e.Text) is { } message ? [message] : []);
        var pane = new TypedTerminal(view, () => sent);
        _ = view.Focus();
        fixture.View.ClickPane();
        Settle(pane.Window);
        return Task.FromResult(pane);
    }

    private static async Task<TypedTerminal> Mate(CancellationToken cancellationToken)
    {
        var connector = Connector();
        var drawer = new MateDrawerViewModel(new FakeSindriApi(), static () => _url, connector);
        var view = new MateDrawer { DataContext = drawer };
        var pane = new TypedTerminal(view, () => connector.Sent);
        drawer.Open();
        await pane.Until(() => !drawer.IsBusy && drawer.StatusText.Length > 0, cancellationToken);
        await drawer.Start();
        await pane.Attached(drawer.Terminal, cancellationToken);
        view.FocusEntry();
        Settle(pane.Window);
        return pane;
    }

    private static async Task<TypedTerminal> Wall(CancellationToken cancellationToken)
    {
        var connector = Connector();
        var model = new WallPaneCardViewModel(Session(), slotNumber: 1, new FakeTimeProvider(A.Noon), isMac: false, connector, static (_, _) => Task.FromResult<string?>(null));
        var view = new WallPaneCard { DataContext = model };
        var pane = new TypedTerminal(view, () => connector.Sent, model);
        model.Connect(_url);
        await pane.Attached(model.Terminal, cancellationToken);
        view.FocusCard();
        model.Terminal.ClickPane();
        Settle(pane.Window);
        return pane;
    }

    private static SessionRowView Session() => new(
        "claude-code/s1",
        "claude-code",
        "Claude Code",
        "s1",
        IdKnown: true,
        "running",
        Asking: null,
        StateSource: "hook",
        Estimated: false,
        Repo: "agentic-workflow",
        Worktree: null,
        new SessionHostView("tmux", "tmux", SocketKind: "default", AttachedClients: 0, Terminal: null, Session: "x", Pane: "%1", Socket: "default"),
        Lane: null,
        LaunchId: null,
        StartedAt: A.Noon,
        Since: A.Noon,
        new SessionFocusView("none", Possible: false, Why: null),
        Title: "one",
        Pid: 2000);

    private Task Attached(TerminalViewViewModel terminal, CancellationToken cancellationToken) => Until(() => terminal.State == TerminalState.Attached, cancellationToken);

    private async Task Until(Func<bool> condition, CancellationToken cancellationToken)
    {
        for (var tries = 0; tries < 200 && !condition(); tries++)
        {
            await Task.Delay(10, cancellationToken);
            Settle(Window);
        }

        Assert.True(condition(), "the terminal never got ready");
    }
}
