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

/// <summary>
/// A text whose fate isn't known keeps its first id and its first route, and a text never goes with one tap to another agent than the one it was typed for (M6).
/// </summary>
[Trait("Lane", "unit")]
public sealed class CardMateAimTests : IDisposable
{
    private const string Live = """{"replyId":"x","outcome":"delivered"}""";
    private const string Typed = "fix the red check";
    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly CardTalk _talk;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    public CardMateAimTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _talk = new CardTalk(api, static () => RemoteSindri.Address(5000), "card_1", _clock);
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat()));
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task A_lost_wake_goes_again_as_a_wake_when_the_seat_says_reply_by_then()
    {
        await Type();
        Assert.Equal(CardLabels.NoAnswer, _talk.Note);
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.Terminal, SeatJson.Seat("reply", "working", "mate", generation: 5)));
        _sindri.On(SeatJson.Reply, Live);
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));

        await _talk.Read();
        Assert.True(_talk.CanSend);
        await Send();

        Assert.Equal((string[])[SeatJson.Wake, SeatJson.Wake], Posts(), StringComparer.Ordinal);
        Assert.Equal((_sindri.Sent[0], string.Empty), (_sindri.Sent[1], _talk.Draft));
    }

    [Fact]
    public async Task A_lost_reply_goes_again_as_a_reply_when_the_seat_says_wake_by_then()
    {
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.Terminal, SeatJson.Seat("reply", "working", "step")));
        await Type();
        Assert.Equal(CardLabels.NoAnswer, _talk.Note);
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat(generation: 5)));
        _sindri.On(SeatJson.Reply, Live);
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));

        await _talk.Read();
        Assert.True(_talk.CanSend);
        await Send();

        Assert.Equal((string[])[SeatJson.Reply, SeatJson.Reply], Posts(), StringComparer.Ordinal);
        Assert.Equal((_sindri.Sent[0], string.Empty), (_sindri.Sent[1], _talk.Draft));
    }

    // why: Sindri looks a known id up before any of these answers, so each of them on the same request proves that the first try never arrived.
    // The first is what main answers when the live agent has ended; the others come from the write of the reply.
    [Theory]
    [InlineData("No agent of this card is running.", "No agent of this card is running.")]
    [InlineData("stale_target", "Nothing was sent, because another agent or question took over on this card. Check your text and send it again.")]
    [InlineData("stale_card", "Nothing was sent, because the card changed in the meantime. Send it again.")]
    [InlineData("target_busy", "Nothing was sent, because another reply is on its way to the agent. Send yours after it.")]
    public async Task A_lost_reply_that_Sindri_never_took_is_settled_and_then_asks_before_it_goes_to_the_cards_agent(string detail, string words)
    {
        await LoseReply();
        _sindri.On(SeatJson.Reply, SeatJson.Refusal("SND-CLI-003", detail), HttpStatusCode.BadRequest);
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));

        await Send();
        Assert.Equal((Typed, words), (_talk.Draft, _talk.Note));
        await Send();
        Assert.Equal((Typed, CardLabels.TapAgain), (_talk.Draft, _talk.Note));
        await Send();

        Assert.Equal((string[])[SeatJson.Reply, SeatJson.Reply, SeatJson.Wake], Posts(), StringComparer.Ordinal);
        Assert.DoesNotContain(ReplyId(), _sindri.Sent[2], StringComparison.Ordinal);
        Assert.Empty(_talk.Draft);
    }

    // why: the lost reply waited at Sindri and was let go there, so its id is spent; only a tap may send the text under another one (#6723)
    [Fact]
    public async Task A_reply_that_waited_and_is_refused_on_send_again_loses_its_id_and_goes_only_by_a_tap()
    {
        await LoseReply();
        _sindri.On(SeatJson.Reply, SeatJson.Refusal("SND-BOARD-013", "This reply was released without proof of delivery; send it again with a new id."), HttpStatusCode.BadRequest);
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));

        await Send();
        await _talk.Read();
        Assert.Equal((Typed, "Sindri refused or released this reply before. Send it again."), (_talk.Draft, _talk.Note));
        Assert.Equal((string[])[SeatJson.Reply, SeatJson.Reply], Posts(), StringComparer.Ordinal);

        await Send();
        Assert.Equal((Typed, CardLabels.TapAgain), (_talk.Draft, _talk.Note));
        await Send();

        Assert.Equal((string[])[SeatJson.Reply, SeatJson.Reply, SeatJson.Wake], Posts(), StringComparer.Ordinal);
        Assert.DoesNotContain(ReplyId(), _sindri.Sent[2], StringComparison.Ordinal);
        Assert.Empty(_talk.Draft);
    }

    // why: the same id is being saved right now, so its fate is open
    [Fact]
    public async Task A_lost_reply_that_Sindri_is_saving_right_now_keeps_its_id()
    {
        await LoseReply();
        _sindri.On(SeatJson.Reply, SeatJson.Refusal("SND-CLI-003", "reply_conflict: this reply id was used for another reply; nothing was sent"), HttpStatusCode.BadRequest);
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));

        await Send();
        await Send();

        Assert.Equal((string[])[SeatJson.Reply, SeatJson.Reply, SeatJson.Reply], Posts(), StringComparer.Ordinal);
        Assert.Equal((Typed, _sindri.Sent[0], _sindri.Sent[0]), (_talk.Draft, _sindri.Sent[1], _sindri.Sent[2]));
    }

    // Any other code says nothing about the id: a refused sign-in, Sindri not ready, a card it can't find.
    [Fact]
    public async Task A_lost_reply_refused_under_another_code_keeps_its_id()
    {
        await LoseReply();
        _sindri.On(SeatJson.Reply, SeatJson.Refusal("SND-API-010"), HttpStatusCode.ServiceUnavailable);
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));

        await Send();
        await Send();

        Assert.Equal((Typed, _sindri.Sent[0], _sindri.Sent[0]), (_talk.Draft, _sindri.Sent[1], _sindri.Sent[2]));
        Assert.DoesNotContain(SeatJson.Wake, _sindri.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_reply_sent_again_that_Sindri_cannot_vouch_for_says_so()
    {
        await LoseReply();
        _sindri.On(SeatJson.Reply, """{"replyId":"x","outcome":"uncertain"}""");

        await Send();

        Assert.Equal((Typed, CardLabels.Uncertain), (_talk.Draft, _talk.Note));
    }

    [Fact]
    public async Task A_text_typed_for_a_live_agent_does_not_go_to_the_cards_agent_with_one_tap()
    {
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.Terminal, SeatJson.Seat("reply", "working", "step")));
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));
        await _talk.Read();
        _talk.Draft = Typed;
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat(generation: 5)));

        await _talk.Read();
        await Send();
        Assert.Equal((Typed, CardLabels.TapAgain), (_talk.Draft, _talk.Note));
        Assert.Empty(Posts());
        await Send();

        Assert.Contains("\"expectSeat\":5", Assert.Single(_sindri.Sent), StringComparison.Ordinal);
        Assert.Empty(_talk.Draft);
    }

    // why: the seat doesn't tell whether a new session goes on with the same conversation, so a new number asks
    [Fact]
    public async Task A_text_typed_for_one_seat_does_not_go_to_the_next_one_with_one_tap()
    {
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));
        await _talk.Read();
        _talk.Draft = Typed;
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat("wake", "idle", "mate", generation: 5)));

        await _talk.Read();
        await Send();
        Assert.Equal((Typed, CardLabels.TapAgain), (_talk.Draft, _talk.Note));
        Assert.Empty(Posts());
        await Send();

        Assert.Contains("\"expectSeat\":5", Assert.Single(_sindri.Sent), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_long_message_of_this_phone_that_the_seat_tells_whole_can_be_taken_back()
    {
        var text = string.Concat(Enumerable.Repeat("fix the red check ", 12));
        var waits = $$""","queued":1,"waiting":[{"requestId":"a","text":"{{text}}","source":"phone","at":"2026-01-01T00:00:00Z"}]""";
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat(more: waits)));

        await _talk.Read();

        var row = Assert.Single(_talk.Waiting);
        Assert.True(row.CanTakeBack);
        Assert.EndsWith("…", row.Text, StringComparison.Ordinal);
        Assert.InRange(row.Text!.Length, 70, 81);
    }

    [Theory]
    [InlineData("delivered", "Your reply arrived. The disk is nearly full.")]
    [InlineData("queued", "The disk is nearly full.")]
    public async Task A_warning_shows_for_a_text_that_arrived_or_waits(string outcome, string words)
    {
        _sindri.On(SeatJson.Wake, SeatJson.Woke(outcome, ""","warning":"The disk is nearly full." """));

        await Type();

        Assert.Equal((string.Empty, words), (_talk.Draft, _talk.Note));
    }

    // A reply to live agent t1 whose answer got lost; by the next read t1 is gone and the seat says wake.
    private async Task LoseReply()
    {
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.Terminal, SeatJson.Seat("reply", "working", "step")));
        await Type();
        Assert.Equal(CardLabels.NoAnswer, _talk.Note);
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat(generation: 5)));
        await _talk.Read();
    }

    private string ReplyId()
    {
        using var body = JsonDocument.Parse(_sindri.Sent[0]);
        return body.RootElement.GetProperty("replyId").GetString()!;   // why: a missing id fails the assertion it is read for
    }

    private string[] Posts() => [.. _sindri.Calls.Where(static c => c.StartsWith("POST", StringComparison.Ordinal))];

    private async Task Type()
    {
        await _talk.Read();
        _talk.Draft = Typed;
        await Send();
    }

    private Task Send() => _talk.Send.Run().WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken);
}

