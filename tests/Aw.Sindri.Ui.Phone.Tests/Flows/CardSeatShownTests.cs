using System.Net;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>Since when a text waits and why, and what a card without a repository says (issue 6763).</summary>
[Trait("Lane", "unit")]
public sealed class CardSeatShownTests : IDisposable
{
    private const string Listed = """{"availability":"unavailable","reason":"none","waiting":[{"replyId":"w1","note":"Your message is waiting and goes in when the agent takes it.","text":"go on","from":"phone"}]}""";
    private const string NoRepo = "because no repository on this computer is named for this card. On the computer, press Start on the card and choose one.";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly CardTalk _talk;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    public CardSeatShownTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        // why: not UTC, so a time written in the wrong zone shows
        _clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("phone", TimeSpan.FromHours(2), "phone", "phone"));
        _talk = new CardTalk(api, static () => RemoteSindri.Address(5000), "card_1", _clock);
    }

    public void Dispose() => _http.Dispose();

    [Theory]
    [InlineData("2026-01-01T00:00:00Z", "Waiting since 02:00")]
    [InlineData("2025-12-31T23:00:00Z", "Waiting since 01:00")]
    [InlineData("2025-12-30T09:05:00Z", "Waiting since Dec 30, 2025 11:05")]
    public async Task A_waiting_text_says_since_when(string at, string since)
    {
        Says(Listed, Message($",\"at\":\"{at}\""));

        await _talk.Read();

        Assert.Equal(since, Assert.Single(_talk.Waiting).Since);
    }

    // why: an older Sindri sends no time, and one that lost it sends the start of 1970
    [Theory]
    [InlineData("")]
    [InlineData(""","at":"1970-01-01T00:00:00+00:00" """)]
    public async Task Without_a_time_no_time_is_claimed(string at)
    {
        Says(Listed, Message(at));

        await _talk.Read();

        Assert.Null(Assert.Single(_talk.Waiting).Since);
    }

    [Fact]
    public async Task The_seat_s_reason_wins_over_the_general_sentence()
    {
        Says(Listed, Message(""","note":"This agent can't report the end of its turn, so Sindri types nothing into it." """));

        await _talk.Read();

        Assert.Equal("This agent can't report the end of its turn, so Sindri types nothing into it.", Assert.Single(_talk.Waiting).Note);
    }

    [Fact]
    public async Task A_message_only_the_seat_lists_has_its_time_and_reason_too()
    {
        Says(SeatJson.NoAgent, Message(""","at":"2026-01-01T00:00:00Z","note":"Another agent works on this card now." """));

        await _talk.Read();

        var row = Assert.Single(_talk.Waiting);
        Assert.Equal(("go on", "Another agent works on this card now.", "Waiting since 02:00"), (row.Text, row.Note, row.Since));
    }

    [Fact]
    public async Task A_send_refused_for_a_card_without_a_repository_says_what_to_do()
    {
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat()));
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-WAKE-017", "Card card_1 names no repo (fix: send the same call with 'repo')", kept: false), HttpStatusCode.Conflict);
        await _talk.Read();
        _talk.Draft = "go on";

        await _talk.Send.Run();

        Assert.Equal(("go on", "Nothing was sent, " + NoRepo), (_talk.Draft, _talk.Note));
    }

    [Fact]
    public async Task A_seat_closed_for_a_card_without_a_repository_says_what_to_do()
    {
        Says(SeatJson.NoAgent, SeatJson.Seat("none", more: ""","refusal":{"code":"SND-WAKE-017","detail":"x","fix":"y"}"""));

        await _talk.Read();

        Assert.Equal((false, "This card can't have an agent, " + NoRepo), (_talk.ShowsBox, _talk.Status));
    }

    private static string Message(string more) =>
        SeatJson.Seat().Replace("\"waiting\":[]", $$"""
            "waiting":[{"requestId":"w1","text":"go on","source":"phone"{{more}}}]
            """, StringComparison.Ordinal);

    private void Says(string reply, string seat) => _sindri.On(SeatJson.Detail, SeatJson.Card(reply, seat));
}
