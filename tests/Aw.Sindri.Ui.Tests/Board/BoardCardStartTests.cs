using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A card's Start asks Sindri for an agent on the card: no work item, no move, one agent per press (issue 6086).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardStartTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Error NotBuilt => new("SND-WAKE-099", ErrorKind.Unavailable, "Waking a card's agent is not built yet; nothing was sent or started");

    private async Task<(BoardHubViewModel Hub, BoardCardViewModel Card)> Selected(string? repo = "acme/app")
    {
        _server.SeedBoards(new ComposedBoardView(
            new BoardRowView("brd_1", "Trailhead", ["To Do", "In Progress", "Done"], repo),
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

    private void Answer(Result<CardWakeResult> answer) => _server.Wake = _ => Task.FromResult(answer);

    [Fact]
    public async Task Start_wakes_the_card_and_neither_moves_it_nor_makes_an_item()
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        _server.CardReplies = FakeSindriApi.NoAgentRead with { Agent = new CardAgentSeatView(Occupant: "mate", State: "working", Route: "wake") };

        await card.Start(Token);

        var sent = Assert.Single(_server.Woken);
        Assert.Equal(("crd_1", string.Empty, "owner"), (sent.Card, sent.Text, sent.Source));   // nothing is typed into the agent
        Assert.Null(sent.ExpectSeat);
        Assert.Empty(_server.Created);
        Assert.DoesNotContain(_server.BoardCallLog, static c => c.StartsWith("move-card", StringComparison.Ordinal));
        Assert.Equal(("To Do", "Agent started.", string.Empty), (card.Column, card.StartLine, card.NoteText));
    }

    [Fact]
    public async Task Leaving_the_card_offers_Start_again()
    {
        var (hub, card) = await Selected();
        using var owned = hub;

        await card.Start(Token);
        hub.CloseDetail();

        Assert.False(card.HasStartLine);
    }

    [Fact]
    public async Task A_second_press_while_the_agent_starts_asks_nothing_new()
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        var held = new TaskCompletionSource<Result<CardWakeResult>>();
        _server.Wake = _ => held.Task;

        var first = card.Start(Token);
        await card.Start(Token);
        var during = (card.IsStarting, card.StartLine, _server.Woken.Count);
        held.SetResult(new CardWakeResult(_server.Woken[0].RequestId, "started"));
        await first;

        Assert.Equal((true, Labels.BoardStartingAgent, 1), during);
        Assert.False(card.IsStarting);
    }

    [Fact]
    public async Task A_Sindri_that_cannot_start_an_agent_yet_says_so_and_keeps_Start()
    {
        var (hub, card) = await Selected(repo: null);
        using var owned = hub;
        Answer(NotBuilt);

        await card.Start(Token);

        Assert.Equal((Labels.CardStartNotBuilt, string.Empty, "To Do"), (card.NoteText, card.StartLine, card.Column));
        Assert.Empty(_server.Created);
    }

    [Theory]
    [InlineData("SND-WAKE-017", true)]
    [InlineData("SND-WAKE-009", false)]
    public async Task Only_a_card_without_a_repository_is_offered_one(string code, bool offered)
    {
        var (hub, card) = await Selected(repo: null);
        using var owned = hub;
        _server.SetupAnswer = BoardCardRailTests.SetupWithRepos("trailhead");
        Answer(new Error(code, ErrorKind.Conflict, "Refused for this card"));

        await card.Start(Token);

        Assert.DoesNotContain("Refused for this card", card.NoteText, StringComparison.Ordinal);
        Assert.Equal(offered, hub.ShowRailRepo);
    }

    [Fact]
    public async Task A_card_without_a_repository_is_asked_to_choose_one_and_not_told_of_a_failure()
    {
        var (hub, card) = await Selected(repo: null);
        using var owned = hub;
        _server.SetupAnswer = BoardCardRailTests.SetupWithRepos("trailhead");
        Answer(new Error("SND-WAKE-017", ErrorKind.Conflict, "Card crd_1 names no repo and neither does its board; nothing was started (fix: send the same call with 'repo')"));

        await card.Start(Token);

        Assert.Equal(("Choose a repository, and the agent starts there.", false), (card.NoteText, card.IsNoteError));
    }

    [Fact]
    public async Task With_no_repository_to_choose_the_card_says_to_add_one()
    {
        var (hub, card) = await Selected(repo: null);
        using var owned = hub;
        _server.SetupAnswer = BoardCardRailTests.SetupWithRepos();
        Answer(new Error("SND-WAKE-017", ErrorKind.Conflict, "Card crd_1 names no repo"));

        await card.Start(Token);

        Assert.Equal((Labels.CardAddRepo, false), (card.NoteText, card.IsNoteError));
    }

    [Theory]
    [InlineData("SND-WAKE-001", false)]
    [InlineData("SND-WAKE-004", false)]
    [InlineData("SND-WAKE-005", false)]
    [InlineData("SND-WAKE-006", false)]
    [InlineData("SND-WAKE-008", true)]
    [InlineData("SND-WAKE-009", false)]
    [InlineData("SND-WAKE-010", true)]
    [InlineData("SND-WAKE-011", false)]
    [InlineData("SND-WAKE-012", false)]
    [InlineData("SND-WAKE-013", false)]
    [InlineData("SND-WAKE-015", false)]
    [InlineData("SND-WAKE-018", false)]
    [InlineData("SND-WAKE-019", true)]
    [InlineData("SND-WAKE-020", true)]
    [InlineData("SND-WAKE-099", true)]
    [InlineData("SND-WAKE-777", false)]
    public async Task A_refused_press_says_why_in_plain_words(string code, bool resumes)
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        Answer(new Error(code, ErrorKind.Conflict, "Card crd_1 was refused (fix: send the same call with 'repo')"));

        await card.Start(Token, resumes);

        Assert.True(card.IsNoteError);
        Assert.All(["crd_", "SND-", "'repo'", "(fix:"], raw => Assert.DoesNotContain(raw, card.NoteText, StringComparison.Ordinal));
        Assert.NotEmpty(card.NoteText);
    }

    [Fact]
    public async Task A_press_after_a_lost_answer_sends_the_same_request_again()
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        Answer(SindriUiErrors.BadStatus.With("/sindri/agents/wake answered 502"));

        await card.Start(Token);
        _server.Wake = null;
        await card.Start(Token);

        Assert.Equal(2, _server.Woken.Count);
        Assert.Equal(_server.Woken[0], _server.Woken[1]);
    }

    [Fact]
    public async Task A_press_after_the_seat_shows_the_agent_asks_anew()
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        Answer(SindriUiErrors.BadStatus.With("/sindri/agents/wake answered 502"));
        await card.Start(Token);
        _server.CardReplies = new CardReplyDetailView(Agent: new CardAgentSeatView(Generation: 1, State: "ended", Resumable: true, Session: "claude-code/snd-1"));
        await hub.LoadReplies(Token);
        _server.Wake = null;

        await card.Start(Token);

        Assert.NotEqual(_server.Woken[0].RequestId, _server.Woken[1].RequestId, StringComparer.Ordinal);
    }

    // the card had two agents before; its seat was not read yet at the press, so their number says nothing about this start
    [Fact]
    public async Task A_press_before_the_seat_was_read_keeps_its_request_when_older_agents_show()
    {
        _server.CardReplies = new CardReplyDetailView();   // no seat in it: not read
        var (hub, card) = await Selected();
        using var owned = hub;
        Answer(SindriUiErrors.BadStatus.With("/sindri/agents/wake answered 502"));
        await card.Start(Token);
        _server.CardReplies = new CardReplyDetailView(Agent: new CardAgentSeatView(Generation: 2, Occupant: "none", State: "none", Route: "wake"));
        await hub.LoadReplies(Token);
        _server.Wake = null;

        await card.Start(Token);

        Assert.Equal(_server.Woken[0].RequestId, _server.Woken[1].RequestId);
    }

    [Fact]
    public async Task A_press_after_a_release_asks_anew()
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        Answer(new CardWakeResult("r", "uncertain"));
        _server.CardReplies = new CardReplyDetailView(Reply: new CardReplyStateView(Availability: "uncertain", PendingReplyId: "req_1"));
        await card.Start(Token);
        await hub.LoadReplies(Token);
        await hub.ReleaseReply(Token);
        _server.Wake = null;

        await card.Start(Token);

        Assert.NotEqual(_server.Woken[0].RequestId, _server.Woken[1].RequestId, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("SND-BOARD-013", null, false)]
    [InlineData("SND-WAKE-001", true, true)]
    [InlineData("SND-JOB-001", null, true)]
    [InlineData("SND-WAKE-009", false, false)]
    [InlineData("SND-WAKE-005", null, false)]
    [InlineData("SND-WAKE-099", null, false)]
    public async Task The_next_press_keeps_the_request_id_unless_the_refusal_says_nothing_was_kept(string code, bool? kept, bool same)
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        var refused = new Error(code, ErrorKind.Conflict, "refused");
        Answer(kept is { } held ? KeptRefusal.Extend(refused, held ? "{\"kept\":true}"u8.ToArray() : "{\"kept\":false}"u8.ToArray()) : refused);

        await card.Start(Token);
        await card.Start(Token);

        Assert.Equal(2, _server.Woken.Count);
        Assert.Equal(same, string.Equals(_server.Woken[0].RequestId, _server.Woken[1].RequestId, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_lost_answer_says_the_agent_may_have_started()
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        Answer(SindriUiErrors.Unreachable.With("127.0.0.1:7410 didn't answer within 120 s"));

        await card.Start(Token);

        Assert.Equal(Labels.CardStartNoAnswer, card.NoteText);
    }

    [Fact]
    public async Task A_Sindri_that_is_not_running_is_a_plain_failure()
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        Answer(SindriUiErrors.NotRunning.With("Sindri is not running"));

        await card.Start(Token);

        Assert.NotEqual(Labels.CardStartNoAnswer, card.NoteText, StringComparer.Ordinal);
        Assert.Contains("SND-UI-001", card.NoteText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_cancelled_start_says_so_keeps_Start_and_the_next_press_asks_anew()
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        Answer(new CardWakeResult("earlier", "cancelled"));

        await card.Start(Token);
        var said = (card.NoteText, card.StartLine);
        await card.Start(Token);

        Assert.Equal((Labels.CardStartCancelled, string.Empty), said);
        Assert.NotEqual(_server.Woken[0].RequestId, _server.Woken[1].RequestId, StringComparer.Ordinal);
    }
}
