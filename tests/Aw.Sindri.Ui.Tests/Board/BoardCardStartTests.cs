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
    public async Task Start_wakes_the_card_with_the_typed_text_and_neither_moves_it_nor_makes_an_item()
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        hub.ReplyDraft = "  begin with the map  ";

        await card.Start(Token);

        var sent = Assert.Single(_server.Woken);
        Assert.Equal(("crd_1", "begin with the map", "owner"), (sent.Card, sent.Text, sent.Source));
        Assert.Null(sent.ExpectSeat);
        Assert.Empty(_server.Created);
        Assert.DoesNotContain(_server.BoardCallLog, static c => c.StartsWith("move-card", StringComparison.Ordinal));
        Assert.Equal(("To Do", "Agent started.", false, string.Empty, string.Empty), (card.Column, card.StartLine, card.ShowStart, card.NoteText, hub.ReplyDraft));
    }

    [Fact]
    public async Task With_nothing_typed_Start_sends_its_own_first_words_and_leaving_the_card_offers_Start_again()
    {
        var (hub, card) = await Selected();
        using var owned = hub;

        await card.Start(Token);
        hub.CloseDetail();

        Assert.Equal(Labels.CardStartText, Assert.Single(_server.Woken).Text);
        Assert.Equal((true, false), (card.ShowStart, card.HasStartLine));
    }

    [Fact]
    public async Task The_reply_box_takes_text_for_the_agent_once_it_started()
    {
        var (hub, card) = await Selected();
        using var owned = hub;
        _server.Wake = body =>
        {
            _server.CardReplies = new CardReplyDetailView(Reply: new CardReplyStateView("ready", "terminal", "launch_1"));
            return Task.FromResult<Result<CardWakeResult>>(new CardWakeResult(body.RequestId, "started"));
        };

        await card.Start(Token);
        hub.ReplyDraft = "and add the elevation";

        Assert.Equal((true, true), (hub.ShowReply, hub.CanSendReply));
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
        var during = (card.IsStarting, card.StartLine, card.ShowStart, _server.Woken.Count);
        held.SetResult(new CardWakeResult(_server.Woken[0].RequestId, "started"));
        await first;

        Assert.Equal((true, Labels.BoardStartingAgent, false, 1), during);
        Assert.False(card.IsStarting);
    }

    [Fact]
    public async Task A_Sindri_that_cannot_start_an_agent_yet_says_so_and_keeps_Start()
    {
        var (hub, card) = await Selected(repo: null);
        using var owned = hub;
        hub.ReplyDraft = "begin";
        Answer(NotBuilt);

        await card.Start(Token);

        Assert.Equal((Labels.CardStartNotBuilt, true, string.Empty, "begin", "To Do"), (card.NoteText, card.ShowStart, card.StartLine, hub.ReplyDraft, card.Column));
        Assert.Empty(_server.Created);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("acme/app", false)]
    public async Task A_refusal_on_a_card_without_a_repository_says_how_to_give_it_one(string? repo, bool asks)
    {
        var (hub, card) = await Selected(repo);
        using var owned = hub;
        Answer(new Error("SND-WAKE-009", ErrorKind.Conflict, "That agent is not installed or not signed in"));

        await card.Start(Token);

        Assert.Contains("not signed in", card.NoteText, StringComparison.Ordinal);
        Assert.Equal(asks, card.NoteText.Contains(Labels.CardStartNeedsRepo(hasIssue: false), StringComparison.Ordinal));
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

    [Theory]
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

        Assert.Equal((Labels.CardStartNoAnswer, true), (card.NoteText, card.ShowStart));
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
        var said = (card.NoteText, card.StartLine, card.ShowStart);
        await card.Start(Token);

        Assert.Equal((Labels.CardStartCancelled, string.Empty, true), said);
        Assert.NotEqual(_server.Woken[0].RequestId, _server.Woken[1].RequestId, StringComparer.Ordinal);
    }
}
