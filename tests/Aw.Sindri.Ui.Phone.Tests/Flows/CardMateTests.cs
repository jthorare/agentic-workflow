using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>The card page talks to the card's own agent whenever its seat says where text goes (M6; docs/teams/linux/seams.md sections 1 and 2).</summary>
[Trait("Lane", "unit")]
public sealed class CardMateTests : IDisposable
{
    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly CardTalk _talk;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    public CardMateTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _talk = new CardTalk(api, static () => RemoteSindri.Address(5000), "card_1", _clock);
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat()));
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task Typing_while_a_step_runs_goes_to_its_agent()
    {
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.Terminal, SeatJson.Seat("reply", "working", "step")));
        _sindri.On(SeatJson.Reply, """{"replyId":"x","outcome":"delivered"}""");
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));

        await Type("fix the red check");

        Assert.Contains(SeatJson.Reply, _sindri.Calls, StringComparer.Ordinal);
        Assert.DoesNotContain(SeatJson.Wake, _sindri.Calls, StringComparer.Ordinal);
        Assert.Empty(_talk.Draft);
    }

    [Fact]
    public async Task Typing_with_no_agent_wakes_the_cards_mate()
    {
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started", ""","occupant":"mate","conversation":"new" """), HttpStatusCode.Accepted);

        await _talk.Read();
        Assert.Equal((true, "No agent is running. Sindri wakes the card's agent with what you send."), (_talk.ShowsBox, _talk.Status));
        await Type("fix the red check");

        using var body = JsonDocument.Parse(Assert.Single(_sindri.Sent));
        var sent = body.RootElement;
        Assert.Equal(("card_1", "fix the red check", "phone", 4L), (sent.GetProperty("card").GetString(), sent.GetProperty("text").GetString(), sent.GetProperty("source").GetString(), sent.GetProperty("expectSeat").GetInt64()));
        var id = sent.GetProperty("requestId").GetString()!;
        Assert.True(Guid.TryParseExact(id, "D", out _), id);
        Assert.DoesNotContain(id, static c => char.IsAsciiLetterUpper(c));
        Assert.Equal((string[])["card", "expectSeat", "requestId", "source", "text"], sent.EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.DoesNotContain(SeatJson.Reply, _sindri.Calls, StringComparer.Ordinal);
        Assert.Equal((string.Empty, "Sindri started a new agent for this card. It has your text."), (_talk.Draft, _talk.Note));
    }

    [Theory]
    [InlineData("delivered", "", "Your reply arrived.")]
    [InlineData("resumed", "", "Sindri woke the card's agent. It goes on with its conversation and has your text.")]
    [InlineData("answered", "", "Your text answered the agent's question.")]
    [InlineData("started", ""","note":"The old conversation\u001b[31m could not be opened." """, "Sindri started a new agent for this card. It has your text. The old conversation could not be opened.")]
    [InlineData("resumed", ""","warning":"The disk is nearly full." """, "Sindri woke the card's agent. It goes on with its conversation and has your text. The disk is nearly full.")]
    public async Task Each_way_a_text_is_taken_has_its_words_and_empties_the_box(string outcome, string more, string words)
    {
        _sindri.On(SeatJson.Wake, SeatJson.Woke(outcome, more));

        await Type("go on");

        Assert.Equal((string.Empty, words), (_talk.Draft, _talk.Note));
    }

    [Fact]
    public async Task A_text_that_waits_shows_as_a_row_and_leaves_the_box()
    {
        _sindri.On(SeatJson.Wake, SeatJson.Woke("queued"));

        await Type("go on");

        Assert.Equal((string.Empty, "go on"), (_talk.Draft, Assert.Single(_talk.Waiting).Text));
    }

    [Theory]
    [InlineData("uncertain", "Sindri can't tell whether the last reply reached the agent. Look at the agent's terminal before you send another one.")]
    [InlineData("dreamt", "Sindri answered something this app doesn't know, so your text is still here. Look at the agent's terminal before you send it again.")]
    public async Task An_answer_that_proves_nothing_keeps_the_text_and_its_id(string outcome, string words)
    {
        _sindri.On(SeatJson.Wake, SeatJson.Woke(outcome));

        await Type("go on");
        Assert.Equal(("go on", words), (_talk.Draft, _talk.Note));
        await Send();

        Assert.Equal(_sindri.Sent[0], _sindri.Sent[1]);
    }

    [Fact]
    public async Task Lost_answer_is_sent_again_with_the_same_id()
    {
        await Type("go on");
        Assert.Equal(("go on", CardLabels.NoAnswer), (_talk.Draft, _talk.Note));

        // The agent started meanwhile, so the seat has a new number. The same request still names the old one.
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat("wake", "working", "mate", generation: 5)));
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));
        await _talk.Read();
        await Send();

        Assert.Equal(2, _sindri.Sent.Count);
        Assert.Equal(_sindri.Sent[0], _sindri.Sent[1]);
        Assert.Empty(_talk.Draft);
    }

    [Fact]
    public async Task A_lost_text_that_the_seat_lists_as_waiting_is_taken()
    {
        await Type("go on");
        using var body = JsonDocument.Parse(_sindri.Sent[0]);
        var waits = $$""","waiting":[{"requestId":"{{body.RootElement.GetProperty("requestId").GetString()}}","text":"go on","source":"phone","at":"2026-01-01T00:00:00Z"}]""";
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat(more: waits)));

        await _talk.Read();

        Assert.Equal((string.Empty, "go on", null), (_talk.Draft, Assert.Single(_talk.Waiting).Text, _talk.Waiting[0].From));
        _ = Assert.Single(_sindri.Sent);
    }

    [Fact]
    public async Task A_message_of_the_computer_that_waits_shows_with_its_sender()
    {
        var waits = ""","queued":1,"waiting":[{"requestId":"a","text":"Rebase\u001b[31m on main first","source":"owner","at":"2026-01-01T00:00:00Z"}]""";
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat(more: waits)));

        await _talk.Read();

        var row = Assert.Single(_talk.Waiting);
        Assert.Equal(("a", "Rebase on main first", CardLabels.FromComputer), (row.Id, row.Text, row.From));
    }

    [Fact]
    public async Task A_new_text_after_one_was_taken_gets_a_new_id()
    {
        _sindri.On(SeatJson.Wake, SeatJson.Woke("delivered"));

        await Type("go on");
        await Type("go on");

        Assert.False(string.Equals(_sindri.Sent[0], _sindri.Sent[1], StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_open_question_stays_open_and_typed_text_goes_to_the_cards_agent()
    {
        var asks = """{"availability":"ready","route":"question","target":"q1","question":"Go on?","choices":["Go on","Stop"]}""";
        _sindri.On(SeatJson.Detail, SeatJson.Card(asks, SeatJson.Seat("wake", "asking", "none", more: ""","question":{"id":"q1","choices":["Go on","Stop"]}""")));
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));

        await _talk.Read();
        Assert.Equal((true, "A question is open. Answer it in Needs You. What you send here goes to the card's agent, and the question stays open."), (_talk.ShowsBox, _talk.Status));
        await Type("what does the column hold?");

        Assert.Equal((string[])[SeatJson.Wake], _sindri.Calls.Where(static c => c.StartsWith("POST", StringComparison.Ordinal)), StringComparer.Ordinal);
    }

    private async Task Type(string text)
    {
        await _talk.Read();
        _talk.Draft = text;
        await Send();
    }

    private Task Send() => _talk.Send.Run().WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken);
}
