using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A card shows the agent's whole last message (issue 5811).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardLastMessageTests
{
    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_line_of_the_message_is_kept()
    {
        var asked = string.Join('\n', Enumerable.Range(1, 30).Select(static i => string.Create(CultureInfo.InvariantCulture, $"question {i}")));
        _server.SeedBoards(BoardSamples.Typical);
        _server.CardReplies = new CardReplyDetailView { Reply = new CardReplyStateView("ready", "terminal", "t", LastMessage: asked) };
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(new Uri("http://127.0.0.1:7480"), Token);
        hub.SelectCard(hub.Columns.SelectMany(static c => c.All).First(static c => c.Id.StartsWith("crd_", StringComparison.Ordinal)));

        await hub.LoadReplies(Token);

        Assert.Equal((true, asked), (hub.HasLastMessage, hub.LastMessageText));
    }
}
