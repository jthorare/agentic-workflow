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

/// <summary>What the card page says when Sindri takes no text for the card's agent, and after a restart of Sindri (M6; docs/teams/linux/seams.md sections 1, 2 and 4).</summary>
[Trait("Lane", "unit")]
public sealed class CardMateRefusalTests : IDisposable
{
    private const string Typed = "fix the red check";
    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly CardTalk _talk;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    public CardMateRefusalTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _talk = new CardTalk(api, static () => RemoteSindri.Address(5000), "card_1", _clock);
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat()));
    }

    public void Dispose() => _http.Dispose();

    // The detail is the same made-up sentence for every code, so only the code can pick the words. These refusals don't say whether Sindri holds the message.
    [Theory]
    [InlineData("SND-WAKE-004", HttpStatusCode.Conflict, "Nothing was sent, because another agent took over on this card. Check your text and send it again.")]
    [InlineData("SND-WAKE-005", HttpStatusCode.Conflict, "Nothing was sent, because another text already waits under this reply. Tap Send again to send yours as a new one.")]
    [InlineData("SND-WAKE-006", HttpStatusCode.Conflict, "Nothing was sent, because too many messages already wait for this card's agent. Send yours when they went in.")]
    [InlineData("SND-WAKE-008", HttpStatusCode.Conflict, "Nothing was sent, because Sindri can't tell whether an earlier message reached the agent. Look at the agent's terminal on the computer first.")]
    [InlineData("SND-WAKE-009", HttpStatusCode.Conflict, "Nothing was sent, because the card's agent is not installed or not signed in on the computer.")]
    [InlineData("SND-WAKE-010", HttpStatusCode.Conflict, "Nothing was sent, because the card's agent is out of usage.")]
    [InlineData("SND-WAKE-011", HttpStatusCode.Conflict, "Nothing was sent, because three tries on this card failed. Look at the card on the computer.")]
    [InlineData("SND-WAKE-012", HttpStatusCode.Forbidden, "Nothing was sent, because Sindri doesn't take this phone as the owner's. Pair it again.")]
    [InlineData("SND-WAKE-099", HttpStatusCode.ServiceUnavailable, "Nothing was sent: made-up detail.")]
    [InlineData("SND-BOARD-003", HttpStatusCode.Forbidden, "Nothing was sent, because the card is hands-off or was removed.")]
    [InlineData("SND-API-010", HttpStatusCode.ServiceUnavailable, "Nothing was sent, because Sindri is catching up. Try again in a moment.")]
    [InlineData("SND-WAKE-777", HttpStatusCode.Conflict, "Nothing was sent: made-up detail (fix: made-up fix)")]
    public async Task Every_wake_refusal_has_its_words(string code, HttpStatusCode status, string words)
    {
        _sindri.On(SeatJson.Wake, SeatJson.Refusal(code), status);

        await Type();

        Assert.Equal((Typed, words, true), (_talk.Draft, _talk.Note, _talk.ShowsBox));
    }

    // why: Sindri's sentence for an open question repeats itself and says "wake"
    [Fact]
    public async Task A_refusal_for_an_open_question_says_where_to_answer_it()
    {
        const string Asks = "The card's run asks a question, and answering it through a wake is not built yet; nothing was sent (fix: answer with 'sindri board card reply')";
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-WAKE-099", Asks), HttpStatusCode.ServiceUnavailable);

        await Type();

        Assert.Equal("Nothing was sent: the card's run asks a question. Answer it in Needs You.", _talk.Note);
    }

    [Fact]
    public async Task A_refused_text_goes_out_under_a_new_id_with_the_seat_of_now()
    {
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-WAKE-004", kept: false), HttpStatusCode.Conflict);
        await Type();
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat(generation: 9)));
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));

        await _talk.Read();
        await Send();
        Assert.Equal((1, CardLabels.TapAgain), (_sindri.Sent.Count, _talk.Note));
        await Send();

        Assert.False(string.Equals(Id(0), Id(1), StringComparison.Ordinal));
        Assert.Contains("\"expectSeat\":9", _sindri.Sent[1], StringComparison.Ordinal);
        Assert.Empty(_talk.Draft);
    }

    [Fact]
    public async Task A_text_that_Sindri_keeps_for_a_full_computer_leaves_the_box()
    {
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-LAUNCH-020", kept: true), HttpStatusCode.ServiceUnavailable);

        await Type();

        Assert.Equal((string.Empty, "Sindri keeps your message, because the computer is short of memory or disk space."), (_talk.Draft, _talk.Note));
        Assert.Equal((Typed, true), (Assert.Single(_talk.Waiting).Text, _talk.Waiting[0].CanTakeBack));
    }

    [Theory]
    [InlineData("SND-WAKE-001", "Sindri can't type into the agent that works on this card. Look at its terminal on the computer.")]
    [InlineData("SND-BOARD-003", "This card is hands-off or was removed, so its agent takes no text.")]
    [InlineData("SND-WAKE-777", "made-up detail made-up fix")]
    public async Task A_seat_that_takes_no_text_says_why_and_shows_no_box(string code, string words)
    {
        var refusal = $$""","refusal":{"code":"{{code}}","detail":"made-up\u001b[31m detail","fix":"made-up fix"}""";
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.Terminal, SeatJson.Seat("none", "working", "step", more: refusal)));

        await Type();

        Assert.Equal((words, false, Typed), (_talk.Status, _talk.CanSend, _talk.Draft));
        Assert.DoesNotContain(_sindri.Calls, static c => c.StartsWith("POST", StringComparison.Ordinal));
        _talk.Draft = string.Empty;
        await _talk.Read();
        Assert.False(_talk.ShowsBox);
    }

    [Theory]
    [InlineData("wake", "dreaming", "mate")]
    [InlineData("wake", "idle", "ghost")]
    [InlineData("teleport", "idle", "mate")]
    [InlineData("reply", "dreaming", "step")]
    public async Task The_phone_sends_nothing_to_an_agent_state_it_does_not_know(string route, string state, string occupant)
    {
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.Terminal, SeatJson.Seat(route, state, occupant)));
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));
        _sindri.On(SeatJson.Reply, """{"replyId":"x","outcome":"delivered"}""");

        await _talk.Read();
        Assert.Equal((false, "This app doesn't know what the card's agent does now, so it sends nothing. Update the app."), (_talk.ShowsBox, _talk.Status));
        _talk.Draft = Typed;
        await Send();

        Assert.Equal((Typed, false), (_talk.Draft, _talk.CanSend));
        Assert.DoesNotContain(_sindri.Calls, static c => c.StartsWith("POST", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("reconnecting", "null", "Reconnecting to the agent. What you send waits for it.")]
    [InlineData("continuing", "\"same\"", "Continuing where it stopped. What you send waits for it.")]
    [InlineData("continuing", "\"new\"", "Continuing with a new agent. The old conversation could not be opened. What you send waits for it.")]
    public async Task After_a_restart_the_card_is_not_red(string state, string conversation, string words)
    {
        var recovery = $$""","recovery":{"state":"{{state}}","try":1,"tries":2,"conversation":{{conversation}},"since":"2026-01-01T00:00:00Z","nextAt":null,"reason":"Sindri restarted.","check":null}""";
        var gone = """{"availability":"unavailable","reason":"The agent's session ended."}""";
        _sindri.On(SeatJson.Detail, SeatJson.Card(gone, SeatJson.Seat("wake", state, "step", more: recovery)));
        _sindri.On(SeatJson.Wake, SeatJson.Woke("queued"));

        await Type();

        Assert.Equal((words, string.Empty, true), (_talk.Status, _talk.Draft, _talk.ShowsBox));
        Assert.Equal(Typed, Assert.Single(_talk.Waiting).Text);
        Assert.Null(_talk.Note);
    }

    [Theory]
    [InlineData("waiting-owner", "Waiting for your answer. The agent starts again when you answer.")]
    [InlineData("needs-check", "Sindri stopped in the middle of a step of this card and can't tell whether the step was done. Look in Needs You.")]
    [InlineData("failed", "Sindri tried twice to go on with this card and stopped. Write to the card's agent here, or look in Needs You.")]
    public async Task A_recovery_that_needs_a_person_says_what_happened_and_where_to_go(string state, string words)
    {
        var recovery = $$""","recovery":{"state":"{{state}}","try":2,"tries":2,"conversation":null,"since":"2026-01-01T00:00:00Z","nextAt":null,"reason":"x","check":null}""";
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat("wake", "paused", "step", more: recovery)));

        await _talk.Read();

        Assert.Equal(words, _talk.Status);
    }

    // The box follows `reply` there, so no sentence may say that a text waits or that the person can write here.
    [Theory]
    [InlineData("reconnecting", "Reconnecting to the agent.")]
    [InlineData("failed", "Sindri tried twice to go on with this card and stopped. Look in Needs You.")]
    public async Task A_recovery_promises_no_writing_where_Sindri_wakes_nobody(string state, string words)
    {
        var recovery = $$""","recovery":{"state":"{{state}}","try":2,"tries":2,"conversation":null,"since":"2026-01-01T00:00:00Z","nextAt":null,"reason":"x","check":null}""";
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat("reply", "paused", "step", more: recovery)));

        await _talk.Read();

        Assert.Equal((words, false), (_talk.Status, _talk.ShowsBox));
    }

    [Fact]
    public async Task Text_stays_in_the_box_until_taken()
    {
        await _talk.Read();
        _talk.Draft = Typed;

        // The seat closes, a read fails, and the seat opens again: the text is there all the time.
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat("none", "working", "step")));
        await _talk.Read();
        Assert.Equal((Typed, true, false), (_talk.Draft, _talk.ShowsBox, _talk.CanSend));
        _sindri.Drop(SeatJson.Detail);
        await _talk.Read();
        Assert.Equal((Typed, true), (_talk.Draft, _talk.ShowsBox));
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat()));
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));
        await _talk.Read();
        Assert.True(_talk.CanSend);
        await Send();

        Assert.Empty(_talk.Draft);
    }

    private string Id(int sent)
    {
        using var body = JsonDocument.Parse(_sindri.Sent[sent]);
        return body.RootElement.GetProperty("requestId").GetString()!;   // why: a missing id fails the assertion it is read for
    }

    private async Task Type()
    {
        await _talk.Read();
        _talk.Draft = Typed;
        await Send();
    }

    private Task Send() => _talk.Send.Run().WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken);
}
