using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>An opened card's terminal has the size of its panel (#7056): the size said before the socket opens reaches it.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardHubDetailFitTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_size_said_before_the_card_opens_reaches_its_new_socket()
    {
        var server = new FakeSindriApi();
        server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_a", "In Progress", "a", sessions: 1) with { Sessions = ["claude-code/a"] }], [], leftBehind: 0, BoardSamples.Github));
        var connector = new FakeTerminalConnector { Script = ["""{"t":"ready","v":1}"""], StaysOpen = true };
        using var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), connector, new FakeTimeProvider(BoardSamples.Noon));
        await hub.Refresh(_url, Token);

        Assert.False(await hub.FitDetailPane(64, 32));   // no socket yet
        Assert.Empty(connector.Opens);
        hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single());

        for (var i = 0; i < 400 && connector.Sent.Count == 0; i++)
        {
            await Task.Delay(5, Token);
        }

        _ = Assert.Single(connector.Opens);
        Assert.Equal([TerminalSocketMessages.Size(64, 32)], connector.Sent);
    }
}
