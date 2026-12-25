using System.Globalization;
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
    private static readonly TimeSpan _pastBudget = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan _stallBound = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task A_line_typed_in_a_stall_arrives_whole_when_its_view_closes()
    {
        _server = StartServer($"cat >> '{Got}'");
        using var source = Source();
        using var connection = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var (run, view) = await View(source, new TerminalSocketLimiter(), connection.Token);

        var client = Client();
        Signal("-STOP");
        await Line(view, "during-stop");
        view.End();
        await connection.CancelAsync();   // what a host does when the client's connection goes
        await RunOut(run);
        Assert.True(Runs(client), "the client was ended with the line still in its pipe");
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

        var client = Client();
        Signal("-STOP");
        await Line(one, "view-one");
        await Line(two, "view-two");
        one.End();
        two.End();
        await RunOut(Task.WhenAll(first, second));
        Assert.True(Runs(client), "the client was ended with the line still in its pipe");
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

        var client = Client();
        Signal("-STOP");
        await Line(view, "during-stop");
        await RunOut(run);
        Assert.True(Runs(client), "the client was ended with the line still in its pipe");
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

    // The clock follows the work: it moves only while a call waits for its budget, and stays under the 30 s after which the stalled client is ended
    // with what waits in its pipe (TmuxControlClient.Stall.cs). What the view waits for otherwise takes real time
    private async Task RunOut(Task run)
    {
        var passed = TimeSpan.Zero;
        var waited = TimeProvider.System.GetTimestamp();
        IReadOnlyCollection<object> before = [];
        while (!run.IsCompleted && TimeProvider.System.GetElapsedTime(waited) < TimeSpan.FromSeconds(30))
        {
            _ = await Task.WhenAny(run, Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, Token));
            var now = _time.Running;
            if (!run.IsCompleted && now.Intersect(before).Any())   // a budget that has run for 100 ms: its call waits
            {
                passed += _pastBudget;
                Assert.True(passed < _stallBound, "the view still waits for a call, and the clock would pass the 30 s bound of the stalled client");
                _time.Advance(_pastBudget);
                now = [];
            }

            before = now;
        }

        await run.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);
    }

    private int Client() => int.Parse(_tmux.Run("list-clients", "-F", "#{client_pid}")!.Trim(), CultureInfo.InvariantCulture);
}
