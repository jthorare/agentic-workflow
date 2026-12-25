using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.TerminalSocket;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.TerminalSocket;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The stall seen from the terminal sockets (issue 6669): a typed line stays whole when its view closes, and apart from another view's line.</summary>
public sealed partial class TmuxStalledServerTests
{
    private static readonly TimeSpan _atOnce = TimeSpan.FromMilliseconds(500);

    [Fact]
    public async Task A_line_typed_in_a_stall_arrives_whole_when_its_view_closes()
    {
        _server = StartServer($"cat >> '{Got}'");
        using var source = Source();
        using var connection = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var (run, view) = await View(source, new TerminalSocketLimiter(), connection.Token);

        Signal("-STOP");
        await Line(view, "during-stop");
        view.End();
        await connection.CancelAsync();   // what a host does when the client's connection goes
        await RunOut(run);
        Signal("-CONT");

        await Arrives("during-stop\n");
    }

    [Fact]
    public async Task Lines_that_two_views_type_in_a_stall_stay_apart()
    {
        _server = StartServer($"cat >> '{Got}'");
        using var source = Source();
        var sockets = new TerminalSocketLimiter();
        var (first, one) = await View(source, sockets, Token);
        var (second, two) = await View(source, sockets, Token);

        Signal("-STOP");
        await Line(one, "view-one");
        await Line(two, "view-two");
        one.End();
        two.End();
        await RunOut(Task.WhenAll(first, second));
        Signal("-CONT");

        await Arrives("view-one\nview-two\n");
    }

    // Sindri's own close (the screen can't be read) drops what still waits: a line it heard must not be left without its Enter
    [Fact]
    public async Task A_line_typed_in_a_stall_stays_whole_when_Sindri_closes_the_view()
    {
        _server = StartServer($"cat >> '{Got}'");
        using var source = Source();
        var (run, view) = await View(source, new TerminalSocketLimiter(), Token);

        Signal("-STOP");
        await Line(view, "during-stop");
        await RunOut(run);
        Signal("-CONT");

        Assert.Equal(4017, view.Closed?.Code);
        await Arrives("during-stop\n");
    }

    private async Task<(Task Run, FakeTerminalChannel View)> View(TmuxTerminalPaneSource source, TerminalSocketLimiter sockets, CancellationToken connection)
    {
        var view = new FakeTerminalChannel("""{"t":"hello","v":1,"token":"t","cols":120,"rows":36}""");
        var session = new TerminalSocketSession(source, static _ => true, TimeProvider.System, sockets);
        var run = session.Run(new SessionRef(AgentId.From("claude-code"), SessionId.From("owners")), view, connection).AsTask();
        await view.WaitForSent(2, Token);   // ready and a first frame
        await Task.Delay(_atOnce, TimeProvider.System, Token);   // the control client attaches beside them
        Assert.False(string.IsNullOrWhiteSpace(_tmux.Run("list-clients", "-F", "#{client_pid}")), "no control client");
        return (run, view);
    }

    // the text and its Enter are two messages, as the app sends them
    private static async Task Line(FakeTerminalChannel view, string text)
    {
        await view.Feed($$"""{"t":"key","text":"{{text}}"}""");
        await view.Feed("""{"t":"key","key":"Enter"}""");
        await Task.Delay(_atOnce, TimeProvider.System, Token);
    }

    // past the client's budget, as often as a call starts to wait for one
    private async Task RunOut(Task run)
    {
        for (var i = 0; i < 100 && !run.IsCompleted; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(6));
            _ = await Task.WhenAny(run, Task.Delay(_atOnce, TimeProvider.System, Token));
        }

        await run.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);
    }
}
