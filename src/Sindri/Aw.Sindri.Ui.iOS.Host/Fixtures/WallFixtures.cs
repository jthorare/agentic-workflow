using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>The Wall with made-up sessions: no socket is opened and no secret is read.</summary>
internal static class WallFixtures
{
    /// <summary>The wall after the link went.</summary>
    /// <param name="home">The home screen on the Wall tab.</param>
    internal static HomeViewModel Away(HomeViewModel home)
    {
        home.Pages.Select(static page => page.Model).OfType<PhoneWallViewModel>().Single().SetWidth(866);   // the open phone's width before the link goes, or it would keep one pane there
        home.Follow(LinkState.Reconnecting(1));
        return home;
    }

    /// <summary>A card's terminal, over the tabs.</summary>
    /// <param name="title">The card's title.</param>
    /// <param name="columns">How wide the computer's window is.</param>
    /// <param name="state">What the words over the terminal are about, or null for a live one with none: "connecting", "ended", "full-screen" or "view-only".</param>
#pragma warning disable CA2000 // why: a fixture lives as long as the screen that shows it
    internal static PhonePage Sheet(string title, int columns = 40, string? state = null) => new(title, new TerminalSheet(() => Open(columns, state)), static () => new TerminalSheetView());

    internal static PhoneTerminal Open(int columns, string? state)
    {
        var terminal = new PhoneTerminal(new CannedTerminals(older: false, columns, state), static () => new Uri("http://127.0.0.1:7415"), new WallTarget("claude-code", "api"));
        if (string.Equals(state, "full-screen", StringComparison.Ordinal))
        {
            SwipeOnce(terminal.View);
        }

        return terminal;
    }
#pragma warning restore CA2000

    // why: the words come at a swipe for older lines, so the fixture makes one once the picture is drawn; they go after their time
    private static void SwipeOnce(Control view)
    {
        void Drawn(object? sender, EventArgs e)
        {
            if (view.GetVisualDescendants().OfType<TerminalPaneControl>().FirstOrDefault() is not { Bounds.Height: > 100 } pane)
            {
                return;
            }

            view.LayoutUpdated -= Drawn;
            Dispatcher.UIThread.Post(() => pane.RaiseEvent(new ScrollGestureEventArgs(1, new Vector(0, -40))), DispatcherPriority.Background);
        }

        view.LayoutUpdated += Drawn;
    }

    /// <summary>The Wall tab.</summary>
    /// <param name="context">What the home screen gives its tabs.</param>
    /// <param name="older">The person swiped back to older lines.</param>
    /// <param name="empty">No session is running.</param>
    internal static PhoneWallViewModel Tab(PhoneTabContext context, bool older, bool empty = false) => new(
        _ => Task.FromResult<Result<SessionList>>(new SessionList(
            empty ? [] : [Session("api", "running"), Session("web", "asking"), Session("docs", "idle")], [], [], new SessionListCounts(3, 1, 0), Empty: null, DateTimeOffset.UnixEpoch)),
        target => new PhoneTerminal(new CannedTerminals(older), context.Address, target),
        context.Clock,
        static (_, _) => { });

    private static SessionRowView Session(string name, string state) => new(
        "claude-code/" + name, "claude-code", "Claude", name, IdKnown: true, state,
        string.Equals(state, "asking", StringComparison.Ordinal) ? new SessionAskingView("approval", "Bash", DateTimeOffset.UnixEpoch) : null,
        "hook", Estimated: false, Repo: "acme/shop", Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch,
        new SessionFocusView("none", Possible: false, Why: null), Title: name, Pid: null);

    private sealed class CannedTerminals(bool older, int columns = 40, string? state = null) : ITerminalConnector
    {
        public async Task<ITerminalLink?> Connect(TerminalOpen open, CancellationToken cancellationToken)
        {
            if (string.Equals(state, "connecting", StringComparison.Ordinal))
            {
                await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            }

            return new CannedLink(older, columns, state);
        }
    }

    private sealed class CannedLink(bool older, int columns, string? state) : ITerminalLink
    {
        private const string Frame = """{"t":"frame","seq":1,"rows":["$ dotnet test","  total: 42","  failed: 0","  succeeded: 42","","> Fix the login timeout","  Reading the retry code","  in the sample app"],"cursor":{"x":0,"y":7},"w":40,"h":8,"inMode":0,"alt":0,"dead":0}""";

        // The person swiped back to these; the computer has gone on since.
        private const string Older = """{"t":"frame","seq":1,"rows":["$ git status","nothing to commit, working tree clean","$ dotnet build","  Build succeeded.","","$ dotnet test","  total: 41","  failed: 1"],"cursor":{"x":0,"y":7},"w":40,"h":8,"back":12,"hist":60,"inMode":0,"alt":0,"dead":0}""";

        // A window of 80 columns, with a line as wide as it.
        private const string Wide = """{"t":"frame","seq":1,"rows":["$ dotnet test --project tests/Sample.Tests --filter-class '*Retry*' --timeout 2m","  total: 42","  failed: 0","  succeeded: 42","","> Fix the login timeout","  Reading the retry code","  in the sample app"],"cursor":{"x":0,"y":7},"w":80,"h":8,"inMode":0,"alt":0,"dead":0}""";

        // A program that fills the screen: every row of it holds something, the first ones too. Few enough to fit, or a swipe would pan instead.
        private readonly Channel<string> _resized = Channel.CreateUnbounded<string>();

        private static readonly string _full = """{"t":"frame","seq":1,"rows":[""" + string.Join(',', Enumerable.Range(1, 16).Select(static i => string.Create(CultureInfo.InvariantCulture, $"\"{i,2}  order {4100 + i}  exported\""))) + """],"cursor":{"x":0,"y":15},"w":40,"h":16,"inMode":0,"alt":1,"dead":0}""";

        // why: only the computer's word ends a view that has drawn; a link that merely breaks is dialled until it answers
        public int? CloseCode => string.Equals(state, "ended", StringComparison.Ordinal) ? 4016 : null;

        public async IAsyncEnumerable<TerminalServerMessage> Read([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if (string.Equals(state, "view-only", StringComparison.Ordinal))
            {
                yield return TerminalSocketMessages.Parse("""{"t":"ready","readOnly":true}""");
            }

            yield return TerminalSocketMessages.Parse(state is not null ? _full : older ? Older : columns == 80 ? Wide : Frame);
            if (CloseCode is null)
            {
                await foreach (var frame in _resized.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                {
                    yield return TerminalSocketMessages.Parse(frame);
                }
            }
        }

        // The window follows the size the phone asks for, as tmux's does, and the shell says it.
        public Task<bool> Send(string json, CancellationToken cancellationToken)
        {
            using var message = JsonDocument.Parse(json);
            if (state is null && !older && columns == 40 && message.RootElement.GetProperty("t").ValueEquals("size"))
            {
                _ = _resized.Writer.TryWrite(Resized(message.RootElement.GetProperty("cols").GetInt32(), message.RootElement.GetProperty("rows").GetInt32()));
            }

            return Task.FromResult(true);
        }

        private static string Resized(int cols, int rows) => string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"t":"frame","seq":2,"rows":["$ dotnet test","  total: 42","  failed: 0","  succeeded: 42","$ stty size","{{rows}} {{cols}}","{{new string('\u2500', cols)}}","$ "],"cursor":{"x":2,"y":7},"w":{{cols}},"h":{{rows}},"inMode":0,"alt":0,"dead":0}""");

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
