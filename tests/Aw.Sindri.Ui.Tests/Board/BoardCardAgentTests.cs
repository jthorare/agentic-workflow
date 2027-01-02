using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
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
                [new("antigravity", "Antigravity", Missing: "not installed"), new("claude-code", "Claude Code", Picked: marked), new("codex", "Codex")]),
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
            [new RailAgentChoice("antigravity", "Antigravity (not installed)", Enabled: false), new RailAgentChoice("claude-code", "Claude Code", Enabled: true), new RailAgentChoice("codex", "Codex", Enabled: true)],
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
    public async Task Start_with_a_picked_agent_sends_the_number_of_the_seat_it_read()
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        Offer(marked: "claude-code", antigravity: null, seat: 3);
        await hub.LoadReplies(Token);

        hub.RailAgent = hub.RailAgents.Single(static a => string.Equals(a.Id, "codex", StringComparison.Ordinal));
        await card.Start(Token);

        var sent = Assert.Single(_server.Woken);
        Assert.Equal(("codex", 3L), (sent.Provider, sent.ExpectSeat));
    }

    // the same request keeps its number (else SND-WAKE-005) until the seat shows a newer agent; the next press is a new request with the new number
    [Theory]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public async Task A_press_after_a_lost_answer_repeats_the_request_until_the_number_grows(long now, bool same)
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        Offer(marked: "claude-code", antigravity: null, seat: 3);
        await hub.LoadReplies(Token);
        hub.RailAgent = hub.RailAgents.Single(static a => string.Equals(a.Id, "codex", StringComparison.Ordinal));
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(SindriUiErrors.BadStatus.With("/sindri/agents/wake answered 502"));
        await card.Start(Token);
        Offer(marked: "claude-code", antigravity: null, seat: now);
        await hub.LoadReplies(Token);

        await card.Start(Token);

        Assert.Equal((3L, now), (_server.Woken[0].ExpectSeat, _server.Woken[1].ExpectSeat));
        Assert.Equal(same, string.Equals(_server.Woken[0].RequestId, _server.Woken[1].RequestId, StringComparison.Ordinal));
    }

    // the seat changed under the press: the next read shows the new seat and must not take the reason away
    [Fact]
    public async Task A_press_refused_for_an_old_seat_keeps_its_reason_when_the_new_seat_shows()
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        Offer(marked: "claude-code", antigravity: null, seat: 3);
        await hub.LoadReplies(Token);
        hub.RailAgent = hub.RailAgents.Single(static a => string.Equals(a.Id, "codex", StringComparison.Ordinal));
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("SND-WAKE-004", ErrorKind.Conflict, "The card's seat changed"));
        await card.Start(Token);
        var said = card.NoteText;

        Offer(marked: "claude-code", antigravity: null, seat: 4);
        await hub.LoadReplies(Token);
        var shown = card.NoteText;
        Offer(marked: "claude-code", antigravity: null, seat: 5);
        await hub.LoadReplies(Token);

        Assert.NotEmpty(said);
        Assert.Equal((said, string.Empty), (shown, card.NoteText));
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

    [Fact]
    public async Task A_line_a_person_picked_is_sent_also_when_it_is_the_marked_one()
    {
        var (hub, card) = await Selected();
        using var owned = hub;

        hub.RailAgent = hub.RailAgents.Single(static a => string.Equals(a.Id, "codex", StringComparison.Ordinal));
        hub.RailAgent = hub.RailAgents.Single(static a => string.Equals(a.Id, "claude-code", StringComparison.Ordinal));
        await card.Start(Token);

        var sent = Assert.Single(_server.Woken);
        Assert.Equal(("claude-code", 0L), (sent.Provider, sent.ExpectSeat));
    }

    // the panel stays open while the card's agent changes: the list follows until a person picks, then keeps the pick
    [Theory]
    [InlineData(null, "codex", null)]
    [InlineData("antigravity", "antigravity", "antigravity")]
    public async Task What_the_list_shows_is_what_starts_after_the_cards_agent_changes(string? picked, string shown, string? sent)
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        Offer(marked: "claude-code", antigravity: null);
        await hub.LoadReplies(Token);
        if (picked is not null)
        {
            hub.RailAgent = hub.RailAgents.Single(a => string.Equals(a.Id, picked, StringComparison.Ordinal));
        }

        Offer(marked: "codex", antigravity: null);
        await hub.LoadReplies(Token);
        Assert.Equal(shown, hub.RailAgent?.Id);
        await card.Start(Token);

        Assert.Equal(sent, Assert.Single(_server.Woken).Provider);
    }

    // an agent that can't start stays the shown one: Start names no other, and the server says why it can't
    [Theory]
    [InlineData("not installed")]
    [InlineData("not signed in")]
    public async Task The_cards_own_agent_that_cannot_start_is_shown_and_no_other_is_sent(string missing)
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        Offer(marked: "antigravity", antigravity: missing);
        await hub.LoadReplies(Token);

        Assert.Equal($"Antigravity ({missing})", hub.RailAgent?.Label);
        Assert.True(hub.ShowRailAgentNote);
        Assert.Contains("Start can't start", hub.RailAgentNote, StringComparison.Ordinal);
        await card.Start(Token);

        Assert.Null(Assert.Single(_server.Woken).Provider);
    }

    // Resume goes on with the card's own conversation: a resumable seat has no list, so an earlier pick is not sent
    [Fact]
    public async Task Resume_never_takes_the_agent_picked_in_the_list()
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        hub.RailAgent = hub.RailAgents.Single(static a => string.Equals(a.Id, "codex", StringComparison.Ordinal));

        _server.CardReplies = FakeSindriApi.NoAgentRead with
        {
            Agent = new CardAgentSeatView(Occupant: "none", State: "ended", Route: "wake", Resumable: true),
        };
        await hub.LoadReplies(Token);
        await card.Start(Token);

        var sent = Assert.Single(_server.Woken);
        Assert.Null(sent.Provider);
        Assert.Null(sent.ExpectSeat);
    }

    private void Offer(string marked, string? antigravity, long seat = 0) => _server.CardReplies = FakeSindriApi.NoAgentRead with
    {
        Agent = new CardAgentSeatView(Generation: seat, Occupant: "none", State: "none", Route: "wake", Choices:
        [
            new("claude-code", "Claude Code", Picked: string.Equals(marked, "claude-code", StringComparison.Ordinal)),
            new("codex", "Codex", Picked: string.Equals(marked, "codex", StringComparison.Ordinal)),
            new("antigravity", "Antigravity", Picked: string.Equals(marked, "antigravity", StringComparison.Ordinal), Missing: antigravity),
        ]),
    };
}
