using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Terminal;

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
#pragma warning disable CA2000 // why: a fixture lives as long as the screen that shows it
    internal static PhonePage Sheet(string title, int columns = 40) => new(
        title, new TerminalSheet(() => new PhoneTerminal(new CannedTerminals(older: false, columns), static () => new Uri("http://127.0.0.1:7415"), new WallTarget("claude-code", "api"))), static () => new TerminalSheetView());
#pragma warning restore CA2000

    /// <summary>The Wall tab.</summary>
    /// <param name="context">What the home screen gives its tabs.</param>
    /// <param name="older">The person swiped back to older lines.</param>
    internal static PhoneWallViewModel Tab(PhoneTabContext context, bool older) => new(
        _ => Task.FromResult<Result<SessionList>>(new SessionList(
            [Session("api", "running"), Session("web", "asking"), Session("docs", "idle")], [], [], new SessionListCounts(3, 1, 0), Empty: null, DateTimeOffset.UnixEpoch)),
        target => new PhoneTerminal(new CannedTerminals(older), context.Address, target),
        context.Clock);

    private static SessionRowView Session(string name, string state) => new(
        "claude-code/" + name, "claude-code", "Claude", name, IdKnown: true, state, Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch,
        new SessionFocusView("none", Possible: false, Why: null), Title: name, Pid: null);

    private sealed class CannedTerminals(bool older, int columns = 40) : ITerminalConnector
    {
        public Task<ITerminalLink?> Connect(TerminalOpen open, CancellationToken cancellationToken) => Task.FromResult<ITerminalLink?>(new CannedLink(older, columns));
    }

    private sealed class CannedLink(bool older, int columns) : ITerminalLink
    {
        private const string Frame = """{"t":"frame","seq":1,"rows":["$ dotnet test","  total: 42","  failed: 0","  succeeded: 42","","> Fix the login timeout","  Reading the retry code","  in the sample app"],"cursor":{"x":0,"y":7},"w":40,"h":8,"inMode":0,"alt":0,"dead":0}""";

        // The person swiped back to these; the computer has gone on since.
        private const string Older = """{"t":"frame","seq":1,"rows":["$ git status","nothing to commit, working tree clean","$ dotnet build","  Build succeeded.","","$ dotnet test","  total: 41","  failed: 1"],"cursor":{"x":0,"y":7},"w":40,"h":8,"back":12,"hist":60,"inMode":0,"alt":0,"dead":0}""";

        // A window of 80 columns, with a line as wide as it.
        private const string Wide = """{"t":"frame","seq":1,"rows":["$ dotnet test --project tests/Sample.Tests --filter-class '*Retry*' --timeout 2m","  total: 42","  failed: 0","  succeeded: 42","","> Fix the login timeout","  Reading the retry code","  in the sample app"],"cursor":{"x":0,"y":7},"w":80,"h":8,"inMode":0,"alt":0,"dead":0}""";

        public int? CloseCode => null;

        public async IAsyncEnumerable<TerminalServerMessage> Read([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return TerminalSocketMessages.Parse(older ? Older : columns == 80 ? Wide : Frame);
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
        }

        public Task<bool> Send(string json, CancellationToken cancellationToken) => Task.FromResult(true);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
