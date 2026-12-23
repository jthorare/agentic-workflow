using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>A port that takes the call and never answers ends as a drop, not as a wait without end.</summary>
[Lane(TestLane.Integration)]
public sealed class TerminalConnectLimitTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_socket_nobody_answers_gives_up()
    {
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();   // connections queue up and get no answer
        var api = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{((IPEndPoint)silent.LocalEndpoint).Port}/"));
        var connector = new WebSocketTerminalConnector(new InMemoryHumanToken("token"), limit: TimeSpan.FromMilliseconds(200));

        var link = await connector.Connect(new TerminalOpen(api, "claude-code", "s1", 80, 24), Token).WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.Null(link);
    }
}
