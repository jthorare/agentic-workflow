using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A reply that Sindri holds until the agent runs again (#6386): it is taken, so the box empties, and its sentence shows until a read lets go of it.</summary>
[Trait("Lane", "unit")]
public sealed class CardReplyWaitingTests : IDisposable
{
    private const string Detail = "GET /sindri/board-cards/card_1";
    private const string Reply = "POST /sindri/boards/cards/card_1/reply";
    private const string Ready = """{"availability":"ready","route":"terminal","target":"t1"}""";
    private const string Held = "The agent is being continued. Your message goes in after that.";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly SindriApiClient _api;
    private readonly CardTalk _talk;

    public CardReplyWaitingTests()
    {
        _http = new HttpClient(_sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        _api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        _talk = new CardTalk(_api, static () => RemoteSindri.Address(5000), "card_1", clock);
        Says(Ready);
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task The_phone_says_that_it_knows_a_reply_that_waits()
    {
        await Type("go on");

        await _talk.Send.Run();

        using var body = JsonDocument.Parse(Assert.Single(_sindri.Sent));
        Assert.Equal(["queued"], body.RootElement.GetProperty("accepts").EnumerateArray().Select(static a => a.GetString()), StringComparer.Ordinal);
    }

    // The desktop app sends through the same client and body.
    [Fact]
    public async Task A_reply_without_accepts_is_the_same_bytes_as_before()
    {
        _ = await _api.ReplyToCard(RemoteSindri.Address(5000), "card_1", new CardReplyBody("r1", "go on", 7, "t1"), TestContext.Current.CancellationToken);

        Assert.Equal("""{"replyId":"r1","text":"go on","expectedVersion":7,"expectedTarget":"t1"}""", Assert.Single(_sindri.Sent));
    }

    [Fact]
    public async Task A_reply_that_waits_empties_the_box_and_shows_its_sentence()
    {
        Queues();
        await Type("go on");
        Says(Waits(id: null));

        await _talk.Send.Run();

        Assert.Empty(_talk.Draft);
        Assert.Null(_talk.Note);
        Assert.Equal([Held], _talk.Waiting);
    }

    [Fact]
    public async Task A_sentence_stays_when_the_read_after_the_send_fails()
    {
        Queues();
        await Type("go on");
        _sindri.Drop(Detail);

        await _talk.Send.Run();

        Assert.Empty(_talk.Draft);
        Assert.Equal([Held], _talk.Waiting);
    }

    [Fact]
    public async Task A_reply_that_waited_and_arrived_loses_its_sentence_and_shows_in_the_history()
    {
        Queues();
        await Type("go on");
        await _talk.Send.Run();
        _talk.Draft = "go on";

        Says(Ready, Arrived(IdOf(0), "go on"));
        await _talk.Read();

        Assert.Empty(_talk.Waiting);
        Assert.Null(_talk.Note);
        Assert.Equal("go on", Assert.Single(_talk.History).Text);
        Assert.Equal("go on", _talk.Draft);   // typed after Sindri took the first one, so it is a new reply
        await _talk.Send.Run();
        Assert.NotEqual(IdOf(0), IdOf(1), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_reply_whose_answer_got_lost_waits_once_when_sent_again()
    {
        await Type("go on");
        await _talk.Send.Run();
        Assert.Equal(("go on", CardLabels.NoAnswer), (_talk.Draft, _talk.Note));
        Queues();
        Says(Waits(IdOf(0)));

        await _talk.Send.Run();

        Assert.Equal(IdOf(0), IdOf(1));
        Assert.Empty(_talk.Draft);
        Assert.Null(_talk.Note);
        Assert.Equal([Held], _talk.Waiting);
    }

    [Fact]
    public async Task A_lost_reply_that_a_read_names_as_waiting_leaves_the_box()
    {
        await Type("go on");
        await _talk.Send.Run();

        Says(Waits(IdOf(0)));
        await _talk.Read();

        Assert.Empty(_talk.Draft);
        Assert.Null(_talk.Note);
        Assert.Equal([Held], _talk.Waiting);
    }

    [Fact]
    public async Task What_was_typed_meanwhile_stays()
    {
        Queues();
        await Type("go on");
        Says(Waits(id: null));
        var held = _sindri.Hold(Reply);

        var sending = _talk.Send.Run();
        _talk.Draft = "and tell me";
        held.SetResult();
        await sending;

        Assert.Equal("and tell me", _talk.Draft);
        Assert.Equal([Held], _talk.Waiting);
    }

    [Fact]
    public async Task A_read_shows_every_waiting_sentence_as_plain_text_also_after_a_restart()
    {
        Says("""{"availability":"unavailable","waiting":[{"replyId":"a","note":"First\u001b[31m\nline"},{"replyId":"b","note":"Second"}]}""");

        await _talk.Read();

        Assert.Equal(["First line", "Second"], _talk.Waiting);
        Assert.Equal((false, string.Empty, false), (_talk.ShowsBox, _talk.Status, _talk.IsBlank));
        var drawn = _talk.Waiting;
        await _talk.Read();
        Assert.Same(drawn, _talk.Waiting);
    }

    [Fact]
    public async Task A_refused_id_gives_the_text_a_new_one_at_the_next_tap()
    {
        await Type("go on");
        await _talk.Send.Run();
        _sindri.On(Reply, """{"title":"SND-WAKE-005","detail":"this reply id waits with another text"}""", HttpStatusCode.Conflict);
        await _talk.Send.Run();
        Assert.Equal("go on", _talk.Draft);
        Assert.Contains("Nothing was sent", _talk.Note, StringComparison.Ordinal);
        Queues();

        await _talk.Send.Run();

        Assert.Equal(IdOf(0), IdOf(1));
        Assert.NotEqual(IdOf(1), IdOf(2), StringComparer.Ordinal);
    }

    private static string Waits(string? id) => $$"""{"availability":"unavailable","waiting":[{"replyId":"{{id ?? "x"}}","note":"{{Held}}"}]}""";

    private static string Arrived(string id, string text) => $$"""{"replyId":"{{id}}","caller":"human:app","text":"{{text}}","at":"{{KnownInstants.Epoch:O}}"}""";

    private string IdOf(int sent)
    {
        using var body = JsonDocument.Parse(_sindri.Sent[sent]);
        return body.RootElement.GetProperty("replyId").GetString()!;   // why: a missing id fails the assertion it is read for
    }

    private void Says(string reply, params string[] replies) => _sindri.On(Detail, $$"""{"card":{"version":7},"replies":[{{string.Join(',', replies)}}],"reply":{{reply}}}""");

    private void Queues() => _sindri.On(Reply, $$"""{"replyId":"x","outcome":"queued","note":"{{Held}}"}""");

    private async Task Type(string text)
    {
        await _talk.Read();
        _talk.Draft = text;
    }
}
