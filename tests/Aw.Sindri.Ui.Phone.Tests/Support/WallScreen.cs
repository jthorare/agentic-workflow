using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>The Wall over two sessions, "a" and "b", each with its own fake computer side, so a test sees which one got a key.</summary>
internal sealed class WallScreen : IDisposable
{
    private readonly PhoneWallViewModel _wall;

    private WallScreen(int columns, int width, int height)
    {
        var frame = """{"t":"frame","seq":1,"rows":[""" + '"' + new string('g', columns) + '"'
            + """],"cursor":{"x":0,"y":0},"w":""" + columns.ToString(System.Globalization.CultureInfo.InvariantCulture) + ""","h":1,"inMode":0,"alt":0,"dead":0}""";
        foreach (var (name, terminals) in Computers)
        {
            for (var i = 0; i < 4; i++)
            {
                var link = terminals.Add();
                link.Say(frame);
                _ = Links.TryAdd(name, link);
            }
        }

        Sessions = [Session("a"), Session("b")];
        _wall = new PhoneWallViewModel(
            _ => Task.FromResult<Result<SessionList>>(new SessionList([.. Sessions], [], [], new SessionListCounts(2, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
            target => new PhoneTerminal(Computers[target.Id], static () => RemoteSindri.Address(5000), target), chat: static (_, _) => { });
        Window = new Window { Width = width, Height = height, Content = new PhoneWallView { DataContext = _wall } };
    }

    internal Window Window { get; }

    /// <summary>The first link of each session, which its pane dials first.</summary>
    internal Dictionary<string, FakeTerminals.FakeLink> Links { get; } = new(StringComparer.Ordinal);

    /// <summary>What the next read says.</summary>
    internal SessionRowView[] Sessions { get; set; }

    /// <summary>Reads the sessions again and lays the page out.</summary>
    internal async Task Read()
    {
        await _wall.Refresh(TestContext.Current.CancellationToken);
        await Settle();
    }

    internal Dictionary<string, FakeTerminals> Computers { get; } = new(StringComparer.Ordinal) { ["a"] = new(), ["b"] = new() };

    internal static async Task<WallScreen> Show(int columns, int width, int height = 678)
    {
        var screen = new WallScreen(columns, width, height);
        screen.Window.Show();
        screen._wall.Show();
        await screen._wall.Refresh(TestContext.Current.CancellationToken);
        await screen.Settle();
        return screen;
    }

    /// <summary>Waits until every pane shows a live picture.</summary>
    internal async Task Settle()
    {
        bool Live() => Panes().Count == _wall.Panes.Count && Panes().TrueForAll(static p => p.Bounds.Width > 50 && !p.Dimmed);
        // why: on a loaded computer 500 turns can pass before the picture is there, so both limits must be over
        var from = TimeProvider.System.GetTimestamp();
        for (var i = 0; !Live() && (i < 500 || TimeProvider.System.GetElapsedTime(from) < TimeSpan.FromSeconds(30)); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Dispatcher.UIThread.RunJobs();
        Assert.True(Live(), "the pictures never went live");
    }

    internal async Task Resize(int width)
    {
        Window.Width = width;
        Dispatcher.UIThread.RunJobs();
        await Settle();
    }

    internal List<TerminalPaneControl> Panes() => [.. Window.GetVisualDescendants().OfType<TerminalPaneControl>().Where(static p => p.IsEffectivelyVisible)];

    /// <summary>The buttons of that name that can be seen, left to right.</summary>
    internal List<Button> Buttons(string name) =>
        [.. Window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal))
            .OrderBy(b => b.TranslatePoint(default, Window)!.Value.X)];

    internal Rect Area(Visual visual) => new(visual.TranslatePoint(default, Window)!.Value, visual.Bounds.Size);

    public void Dispose()
    {
        Window.Close();
        _wall.Dispose();
    }

    /// <summary>Runs on the UI thread at a text size.</summary>
    internal static Task<bool> OnUi(double text, Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(WallScreen).Assembly).Dispatch(
        async () =>
        {
            PhoneTextScale.Apply(Application.Current!.Resources, text);
            try
            {
                await body();
            }
            finally
            {
                PhoneTextScale.Apply(Application.Current!.Resources, 1);
            }

            return true;
        },
        TestContext.Current.CancellationToken);

    private static SessionRowView Session(string id) => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, "running", Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch, new SessionFocusView("none", Possible: false, Why: null),
        Title: "the sample session " + id + " with a long name", Pid: null);
}
