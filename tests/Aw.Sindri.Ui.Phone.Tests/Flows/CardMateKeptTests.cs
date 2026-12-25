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
/// A refused wake says whether Sindri holds the message (`kept`, issue 6030). Held: it waits, and the box empties. Not held: nothing was sent. Not said: Sindri
/// couldn't look, so the text keeps its id and the page claims nothing about an earlier try.
/// </summary>
[Trait("Lane", "unit")]
public sealed class CardMateKeptTests : IDisposable
{
    private const string Typed = "fix the red check";
    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly CardTalk _talk;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    public CardMateKeptTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _talk = new CardTalk(api, static () => RemoteSindri.Address(5000), "card_1", _clock);
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat()));
    }

    public void Dispose() => _http.Dispose();

    // why: SND-WAKE-001 always holds the message, also from a Sindri that doesn't say so
    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public async Task A_message_that_Sindri_holds_for_an_agent_it_cannot_type_into_waits_and_is_not_sent_again(bool? kept)
    {
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-WAKE-001", kept: kept), HttpStatusCode.Conflict);

        await Type();

        Assert.Equal((string.Empty, "Sindri can't type into the agent that works on this card now. It keeps your message for the agent. Look at its terminal on the computer."), (_talk.Draft, _talk.Note));
        var row = Assert.Single(_talk.Waiting);
        Assert.Equal((Typed, true), (row.Text, row.CanTakeBack));
        Assert.False(_talk.CanSend);
        _ = Assert.Single(_sindri.Sent);
    }

    [Fact]
    public async Task A_message_that_Sindri_never_took_stays_in_the_box_and_goes_again_under_a_new_id()
    {
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-WAKE-006", kept: false), HttpStatusCode.Conflict);

        await Type();
        Assert.Equal((Typed, "Nothing was sent, because too many messages already wait for this card's agent. Send yours when they went in."), (_talk.Draft, _talk.Note));
        await Send();

        Assert.False(string.Equals(Id(0), Id(1), StringComparison.Ordinal));
        Assert.Empty(_talk.Waiting);
    }

    // Sindri couldn't look whether it has the message: the request was unreadable, the caller was refused, or the views lag.
    [Theory]
    [InlineData("SND-INPUT-001", HttpStatusCode.BadRequest)]
    [InlineData("SND-WAKE-007", HttpStatusCode.Forbidden)]
    [InlineData("SND-WAKE-012", HttpStatusCode.Forbidden)]
    [InlineData("SND-API-010", HttpStatusCode.ServiceUnavailable)]
    [InlineData("SND-API-011", HttpStatusCode.ServiceUnavailable)]
    public async Task A_refusal_that_does_not_say_keeps_the_text_and_its_id(string code, HttpStatusCode status)
    {
        _sindri.On(SeatJson.Wake, SeatJson.Refusal(code), status);

        await Type();
        Assert.Equal(Typed, _talk.Draft);
        Assert.StartsWith("Nothing was sent", _talk.Note, StringComparison.Ordinal);
        await Send();

        Assert.Equal(_sindri.Sent[0], _sindri.Sent[1]);
    }

    [Theory]
    [InlineData("SND-API-010", "Sindri refused this try, because Sindri is catching up. Try again in a moment. An earlier try may have arrived, so your text is still here. Sending it again never delivers it twice.")]
    [InlineData("SND-WAKE-777", "Sindri refused this try: made-up detail (fix: made-up fix). An earlier try may have arrived, so your text is still here. Sending it again never delivers it twice.")]
    public async Task After_a_lost_answer_a_refusal_that_does_not_say_never_claims_that_nothing_was_sent(string code, string words)
    {
        await Type();
        Assert.Equal(CardLabels.NoAnswer, _talk.Note);
        _sindri.On(SeatJson.Wake, SeatJson.Refusal(code), HttpStatusCode.ServiceUnavailable);

        await Send();
        Assert.Equal((Typed, words), (_talk.Draft, _talk.Note));
        await Send();

        Assert.Equal((3, _sindri.Sent[0], _sindri.Sent[0]), (_sindri.Sent.Count, _sindri.Sent[1], _sindri.Sent[2]));
    }

    [Theory]
    [InlineData("uncertain")]
    [InlineData("dreamt")]
    public async Task After_an_answer_that_proves_nothing_a_refusal_that_does_not_say_never_claims_that_nothing_was_sent(string outcome)
    {
        _sindri.On(SeatJson.Wake, SeatJson.Woke(outcome));
        await Type();
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-API-010"), HttpStatusCode.ServiceUnavailable);

        await Send();

        Assert.Equal((Typed, "Sindri refused this try, because Sindri is catching up. Try again in a moment. An earlier try may have arrived, so your text is still here. Sending it again never delivers it twice."), (_talk.Draft, _talk.Note));
        Assert.Equal(_sindri.Sent[0], _sindri.Sent[1]);
    }

    // why: Sindri looks a known id up first, so "not held" after a lost answer proves that the first try never arrived
    [Fact]
    public async Task After_a_lost_answer_a_refusal_that_says_not_held_frees_the_id()
    {
        await Type();
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-WAKE-009", kept: false), HttpStatusCode.Conflict);

        await Send();
        Assert.Equal((Typed, "Nothing was sent, because the card's agent is not installed or not signed in on the computer."), (_talk.Draft, _talk.Note));
        await Send();

        Assert.Equal(Id(0), Id(1));
        Assert.False(string.Equals(Id(1), Id(2), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public async Task An_id_that_belongs_to_another_request_is_never_used_again(bool? kept)
    {
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-WAKE-005", kept: kept), HttpStatusCode.Conflict);

        await Type();
        Assert.Equal((Typed, CardLabels.TakenId), (_talk.Draft, _talk.Note));
        await Send();

        Assert.False(string.Equals(Id(0), Id(1), StringComparison.Ordinal));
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

