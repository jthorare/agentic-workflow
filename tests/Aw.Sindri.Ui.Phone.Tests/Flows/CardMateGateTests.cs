using System.Net;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>
/// The card page offers the card's own agent only where Sindri says that it wakes one (M6). Three computers: one with no seat (before issue 6030), one with the
/// contract only (the wake call answers SND-WAKE-099), and one that wakes. On the first two the page is as it was.
/// </summary>
[Trait("Lane", "unit")]
public sealed class CardMateGateTests : IDisposable
{
    private const string Reason = "No agent of this card is running.";
    private const string NotBuilt = "Waking a card's agent is not built yet; nothing was sent or started (fix: use 'sindri board card reply' for a live agent)";
    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly CardTalk _talk;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    public CardMateGateTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _talk = new CardTalk(api, static () => RemoteSindri.Address(5000), "card_1", _clock);
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-WAKE-099", NotBuilt), HttpStatusCode.ServiceUnavailable);
    }

    public void Dispose() => _http.Dispose();

    // The first is a Sindri from before the seat, the second is main today: the field is left out or null while the read is not built.
    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    public async Task Without_a_seat_a_card_with_no_agent_has_no_box_and_nothing_is_sent(string? agent)
    {
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, agent));

        await _talk.Read();
        Assert.Equal((false, false, Reason, null), (_talk.ShowsBox, _talk.CanSend, _talk.Status, _talk.Note));
        Assert.Empty(_talk.Waiting);
        _talk.Draft = "go on";
        await Send();

        Assert.Equal(("go on", null), (_talk.Draft, _talk.Note));
        Assert.DoesNotContain(_sindri.Calls, static c => c.StartsWith("POST", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    public async Task Without_a_seat_a_live_agent_gets_its_reply_as_before(string? agent)
    {
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.Terminal, agent));
        _sindri.On(SeatJson.Reply, """{"replyId":"x","outcome":"delivered"}""");

        await _talk.Read();
        Assert.Equal(CardLabels.ToTerminal, _talk.Status);
        _talk.Draft = "go on";
        await Send();

        Assert.Equal((string[])[SeatJson.Reply], _sindri.Calls.Where(static c => c.StartsWith("POST", StringComparison.Ordinal)), StringComparer.Ordinal);
        Assert.Equal((string.Empty, CardLabels.Delivered), (_talk.Draft, _talk.Note));
    }

    [Fact]
    public async Task A_seat_that_names_the_call_as_not_built_leaves_the_page_as_before()
    {
        var closed = SeatJson.Seat("none", more: $$""","refusal":{"code":"SND-WAKE-099","detail":"{{NotBuilt}}","fix":"x"}""");
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, closed));

        await _talk.Read();

        Assert.Equal((false, false, Reason), (_talk.ShowsBox, _talk.CanSend, _talk.Status));
    }

    // The seat as linux serves it for every card before waking works, every field of it. The reply box follows `reply`, as today.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_seat_of_a_Sindri_that_wakes_nobody_yet_changes_nothing(bool live)
    {
        const string Seat = """{"generation":0,"occupant":"none","state":"none","route":"none","resumable":false,"queued":0,"waiting":[],"refusal":{"code":"SND-WAKE-099","detail":"Waking a card's agent is not built yet; nothing was sent or started","fix":"use 'sindri board card reply' for a live agent"}}""";
        _sindri.On(SeatJson.Detail, SeatJson.Card(live ? SeatJson.Terminal : SeatJson.NoAgent, Seat));
        _sindri.On(SeatJson.Reply, """{"replyId":"x","outcome":"delivered"}""");

        await _talk.Read();
        Assert.Equal((live, live ? CardLabels.ToTerminal : Reason, null), (_talk.ShowsBox, _talk.Status, _talk.Note));
        Assert.Empty(_talk.Waiting);
        _talk.Draft = "go on";
        Assert.Equal(live, _talk.CanSend);
        await Send();

        Assert.Equal(live ? (string[])[SeatJson.Reply] : [], _sindri.Calls.Where(static c => c.StartsWith("POST", StringComparison.Ordinal)), StringComparer.Ordinal);
        Assert.Equal(live ? string.Empty : "go on", _talk.Draft);
        Assert.Equal(live ? CardLabels.Delivered : null, _talk.Note);
    }

    // why: a Sindri could serve the seat before its wake call works. One refused send is the proof, and after it nothing on the page promises.
    [Fact]
    public async Task A_seat_whose_wake_call_is_not_built_goes_back_to_the_page_as_before()
    {
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat()));
        await _talk.Read();
        _talk.Draft = "go on";
        await Send();
        Assert.Equal(("go on", "Nothing was sent, because the Sindri on this computer can't wake a card's agent yet.", Reason), (_talk.Draft, _talk.Note, _talk.Status));

        await Send();
        _talk.Draft = string.Empty;
        await _talk.Read();

        Assert.Equal((false, false, Reason), (_talk.ShowsBox, _talk.CanSend, _talk.Status));
        _ = Assert.Single(_sindri.Calls, static c => string.Equals(c, SeatJson.Wake, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_seat_that_wakes_shows_the_box_and_takes_the_text()
    {
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat()));
        _sindri.On(SeatJson.Wake, SeatJson.Woke("resumed"));

        await _talk.Read();
        Assert.Equal((true, "No agent is running. Sindri wakes the card's agent with what you send."), (_talk.ShowsBox, _talk.Status));
        _talk.Draft = "go on";
        await Send();

        Assert.Equal((string.Empty, "Sindri woke the card's agent. It goes on with its conversation and has your text."), (_talk.Draft, _talk.Note));
    }

    // why: a failed start comes as a refusal too, with the route 'wake'; it blocks nothing
    [Fact]
    public async Task A_seat_that_says_why_the_last_start_failed_still_takes_the_text()
    {
        var failed = SeatJson.Seat(more: ""","refusal":{"code":"SND-LAUNCH-009","detail":"The agent didn't start in time.","fix":"Press Start to try again."}""");
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, failed));
        _sindri.On(SeatJson.Wake, SeatJson.Woke("started"));

        await _talk.Read();
        _talk.Draft = "go on";
        Assert.Equal((true, true), (_talk.ShowsBox, _talk.CanSend));
        await Send();

        Assert.Equal(string.Empty, _talk.Draft);
    }

    private Task Send() => _talk.Send.Run().WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken);
}
