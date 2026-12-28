using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The list of agents beside Start (issue 6916): what it offers, and what Start sends.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardAgentTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<(BoardHubViewModel Hub, BoardCardViewModel Card)> Selected(bool marked = true)
    {
        _server.CardReplies = FakeSindriApi.NoAgentRead with
        {
            Agent = new CardAgentSeatView(Occupant: "none", State: "none", Route: "wake", Choices:
                [new("claude-code", "Claude Code", Picked: marked), new("codex", "Codex"), new("antigravity", "Antigravity", Missing: "not installed")]),
        };
        _server.SeedBoards(new ComposedBoardView(
            new BoardRowView("brd_1", "Trailhead", ["To Do", "In Progress", "Done"], "acme/app"),
            [BoardSamples.Card("crd_1", "To Do", "Plan the route")],
            [],
            LeftBehind: 0,
            BoardSamples.Github));
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        var card = hub.Columns[0].Cards.Single();
        hub.SelectCard(card);
        return (hub, card);
    }

    [Fact]
    public async Task Every_offered_agent_is_listed_and_one_that_is_missing_says_why_and_cannot_be_picked()
    {
        var (hub, _) = await Selected();
        using var owned = hub;

        Assert.True(hub.ShowRailAgent);
        Assert.Equal(
            [new RailAgentChoice("claude-code", "Claude Code", Enabled: true), new RailAgentChoice("codex", "Codex", Enabled: true), new RailAgentChoice("antigravity", "Antigravity (not installed)", Enabled: false)],
            hub.RailAgents);
        Assert.Equal(("claude-code", string.Empty), (hub.RailAgent?.Id, hub.RailAgentNote));
    }

    [Fact]
    public async Task Start_sends_the_picked_agent_with_the_seat_number()
    {
        var (hub, card) = await Selected();
        using var owned = hub;

        hub.RailAgent = hub.RailAgents.Single(static a => string.Equals(a.Id, "codex", StringComparison.Ordinal));
        Assert.Contains("only in its terminal", hub.RailAgentNote, StringComparison.Ordinal);
        await card.Start(Token);

        var sent = Assert.Single(_server.Woken);
        Assert.Equal(("codex", 0L), (sent.Provider, sent.ExpectSeat));
    }

    [Fact]
    public async Task Start_without_a_choice_names_no_agent()
    {
        var (hub, card) = await Selected();
        using var owned = hub;

        await card.Start(Token);

        var sent = Assert.Single(_server.Woken);
        Assert.Null(sent.Provider);
        Assert.Null(sent.ExpectSeat);
    }

    [Fact]
    public async Task A_picked_agent_is_named_when_the_cards_own_agent_is_not_in_the_list()
    {
        var (hub, card) = await Selected(marked: false);
        using var owned = hub;

        hub.RailAgent = hub.RailAgents.Single(static a => string.Equals(a.Id, "codex", StringComparison.Ordinal));
        await card.Start(Token);

        var sent = Assert.Single(_server.Woken);
        Assert.Equal(("codex", 0L), (sent.Provider, sent.ExpectSeat));
    }
}
