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

/// <summary>A reply to a card's agent: the text stays until Sindri took it, and nothing is sent twice.</summary>
[Trait("Lane", "unit")]
public sealed class CardReplyTests : IDisposable
{
    private const string Detail = "GET /sindri/board-cards/card_1";
    private const string Reply = "POST /sindri/boards/cards/card_1/reply";
    private const string Release = Reply + "/release";
    private const string Pending = "6f1c1e0e-0000-4000-8000-000000000001";
    private const string Ready = """{"availability":"ready","route":"terminal","target":"t1","lastMessage":"Done.\nWhat next?"}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly CardTalk _talk;

    public CardReplyTests()
    {
        _http = new HttpClient(_sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        _talk = new CardTalk(api, static () => RemoteSindri.Address(5000), "card_1", clock);
        Says(Ready);
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task A_reply_that_arrived_empties_the_box()
    {
        Answers("delivered");
        await Type("Ship it");

        await _talk.Send.Run();

        Assert.Equal((string.Empty, CardLabels.Delivered), (_talk.Draft, _talk.Note));
        using var body = JsonDocument.Parse(Assert.Single(_sindri.Sent));
        Assert.Equal(("Ship it", 7, "t1"), (Text(body, "text"), body.RootElement.GetProperty("expectedVersion").GetInt32(), Text(body, "expectedTarget")));
        _talk.Draft = "And";
        Assert.Null(_talk.Note);
    }

    [Fact]
    public async Task A_reply_whose_answer_got_lost_stays_and_goes_again_under_the_same_id()
    {
        await Type("Ship it");

        await _talk.Send.Run();

        Assert.Equal(("Ship it", CardLabels.NoAnswer), (_talk.Draft, _talk.Note));
        _ = Assert.Single(_sindri.Sent);

        Answers("delivered");
        await _talk.Send.Run();
        Assert.Equal(2, _sindri.Sent.Count);
        Assert.Equal(IdOf(0), IdOf(1));
        Assert.Empty(_talk.Draft);
    }

    [Fact]
    public async Task A_lost_reply_that_shows_up_in_the_history_counts_as_arrived()
    {
        await Type("Ship it");
        await _talk.Send.Run();

        Says(Ready, Arrived(IdOf(0), "human:app", "Ship it"));
        await _talk.Read();

        Assert.Equal((string.Empty, CardLabels.Delivered), (_talk.Draft, _talk.Note));
        Assert.Equal("Ship it", Assert.Single(_talk.History).Text);
        _ = Assert.Single(_sindri.Sent);
    }

    [Fact]
    public async Task Another_text_after_a_lost_answer_is_another_reply()
    {
        await Type("Ship it");
        await _talk.Send.Run();
        _talk.Draft = "Don't ship it";

        await _talk.Send.Run();

        Assert.NotEqual(IdOf(0), IdOf(1), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_lost_reply_keeps_its_id_across_another_lost_reply()
    {
        await Type("Ship it");
        _sindri.Drop(Detail);
        await _talk.Send.Run();
        _talk.Draft = "Hold on";
        await _talk.Send.Run();
        _talk.Draft = "Ship it";
        await _talk.Send.Run();

        Assert.NotEqual(IdOf(0), IdOf(1), StringComparer.Ordinal);
        Assert.Equal(IdOf(0), IdOf(2));
    }

    [Fact]
    public async Task A_lost_text_typed_again_is_not_sent_twice_once_a_read_shows_that_it_arrived()
    {
        await Type("Ship it");
        await _talk.Send.Run();
        _talk.Draft = "Hold on";
        await _talk.Send.Run();
        _talk.Draft = "Ship it";

        Says(Ready, Arrived(IdOf(0), "human:app", "Ship it"));
        await _talk.Read();

        Assert.Equal((string.Empty, CardLabels.Delivered, false), (_talk.Draft, _talk.Note, _talk.CanSend));
    }

    [Fact]
    public async Task A_refusal_says_why_keeps_the_text_and_frees_its_id()
    {
        _sindri.On(Reply, """{"type":"about:blank","title":"SND-CLI-003","status":400,"detail":"a terminal takes one line without control characters; nothing was sent"}""", HttpStatusCode.BadRequest);
        await Type("Ship it");

        await _talk.Send.Run();
        await _talk.Send.Run();

        Assert.Equal("Ship it", _talk.Draft);
        Assert.Contains("a terminal takes one line", _talk.Note, StringComparison.Ordinal);
        Assert.NotEqual(IdOf(0), IdOf(1), StringComparer.Ordinal);
    }

    [Fact]
    public async Task What_is_typed_while_a_reply_is_on_its_way_stays()
    {
        Answers("delivered");
        await Type("Ship it");
        var held = _sindri.Hold(Reply);

        var sending = _talk.Send.Run();
        Assert.False(_talk.CanSend);
        _talk.Draft = "And tell me";
        held.SetResult();
        await sending;

        Assert.Equal("And tell me", _talk.Draft);
        Assert.True(_talk.CanSend);
    }

    [Fact]
    public async Task An_uncertain_reply_is_released_only_after_a_second_yes()
    {
        await Type("Ship it");
        Answers("uncertain");
        Says(Uncertain(Pending));
        await _talk.Send.Run();
        Says(Uncertain(IdOf(0)));
        await _talk.Read();
        Assert.Equal((false, true, CardLabels.Uncertain, "Ship it"), (_talk.CanSend, _talk.CanRelease, _talk.Status, _talk.Draft));
        _sindri.On(Release, """{"replyId":"x","outcome":"released"}""");

        await _talk.Release.Run();
        Assert.DoesNotContain(Release, _sindri.Calls, StringComparer.Ordinal);
        await _talk.AskRelease.Run();
        await _talk.KeepWaiting.Run();
        await _talk.Release.Run();
        Assert.DoesNotContain(Release, _sindri.Calls, StringComparer.Ordinal);

        await _talk.AskRelease.Run();
        Assert.True(_talk.AsksRelease);
        Says(Ready);
        await _talk.Release.Run();

        Assert.Equal(IdOf(0), IdOf(1));
        Assert.Equal((false, false, CardLabels.Released, true), (_talk.AsksRelease, _talk.CanRelease, _talk.Note, _talk.CanSend));
        Answers("delivered");
        await _talk.Send.Run();
        Assert.NotEqual(IdOf(0), IdOf(2), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("drain_unverified")]
    [InlineData("reply_not_active: that send already ended")]
    public async Task A_refused_release_reads_as_a_sentence(string detail)
    {
        Says(Uncertain(Pending));
        await _talk.Read();
        _sindri.On(Release, $$"""{"title":"SND-CLI-003","detail":"{{detail}}"}""", HttpStatusCode.BadRequest);

        await _talk.AskRelease.Run();
        await _talk.Release.Run();

        Assert.NotNull(_talk.Note);
        Assert.DoesNotContain('_', _talk.Note);
        Assert.True(_talk.CanRelease);
    }

    [Theory]
    [InlineData("reply_not_active: no send with that id", "This reply was not released.")]
    [InlineData("reply_not_active: that send already ended", "Nothing to release: Sindri already knows what became of this reply.")]
    public async Task A_release_that_finds_nothing_says_only_what_Sindri_said(string detail, string words)
    {
        Says(Uncertain(Pending));
        await _talk.Read();
        _sindri.On(Release, $$"""{"title":"SND-CLI-003","detail":"{{detail}}"}""", HttpStatusCode.BadRequest);

        await _talk.AskRelease.Run();
        await _talk.Release.Run();

        Assert.Equal(words, _talk.Note);
    }

    [Fact]
    public async Task A_message_that_waits_ahead_is_said_in_words()
    {
        _sindri.On(Reply, """{"title":"SND-CLI-003","detail":"queue_first: an earlier message still waits for this agent; nothing was sent (fix: take it back, or send again later)"}""", HttpStatusCode.BadRequest);
        await Type("Ship it");

        await _talk.Send.Run();

        Assert.Equal(("Ship it", "Nothing was sent, because an earlier message still waits for this agent. Send yours after it."), (_talk.Draft, _talk.Note));
    }

    [Fact]
    public async Task Releasing_somebody_else_s_reply_keeps_the_id_of_the_lost_one()
    {
        await Type("Ship it");
        await _talk.Send.Run();
        Says(Uncertain(Pending));
        await _talk.Read();
        _sindri.On(Release, """{"replyId":"x","outcome":"released"}""");
        await _talk.AskRelease.Run();
        Says(Ready);
        await _talk.Release.Run();

        Answers("delivered");
        await _talk.Send.Run();

        Assert.Equal((Pending, IdOf(0)), (IdOf(1), IdOf(2)));
    }

    [Fact]
    public async Task A_question_of_the_run_takes_no_typed_reply_but_a_typed_text_stays()
    {
        const string Asks = """{"availability":"ready","route":"question","target":"q1","question":"Drop the column?","choices":["Yes","No"]}""";
        Says(Asks);
        await _talk.Read();
        Assert.Equal(("Drop the column?", false, false), (_talk.Question, _talk.ShowsBox, _talk.CanSend));

        Says(Ready);
        await Type("Half a thou");
        Says(Asks);
        await _talk.Read();

        Assert.Equal(("Half a thou", true, false, CardLabels.AsksNow), (_talk.Draft, _talk.ShowsBox, _talk.CanSend, _talk.Status));
    }

    [Fact]
    public async Task A_card_with_no_agent_says_why()
    {
        Says("""{"availability":"unavailable","reason":"No agent of this card is running."}""");

        await _talk.Read();

        Assert.Equal((false, "No agent of this card is running."), (_talk.ShowsBox, _talk.Status));
    }

    [Fact]
    public async Task The_history_is_plain_text_oldest_first()
    {
        Says(Ready, Arrived("b", "session:cli", "Second\\u001b[31m\\nline"), Arrived("a", "human:app", "First"));

        await _talk.Read();

        Assert.Equal([new("You · 00:00", "First"), new CardReplyLine("session:cli · 00:00", "Second\nline")], _talk.History);
        Assert.Equal("Done.\nWhat next?", _talk.LastMessage);
        var drawn = _talk.History;
        await _talk.Read();
        Assert.Same(drawn, _talk.History);
    }

    [Fact]
    public async Task A_long_message_shows_its_start_until_asked()
    {
        var said = new string('a', 900);
        Says($$"""{"availability":"ready","route":"terminal","target":"t1","lastMessage":"{{said}}"}""");
        await _talk.Read();
        Assert.True(_talk.HasMore);
        Assert.InRange(_talk.LastMessage!.Length, 100, 400);

        await _talk.ShowAll.Run();
        await _talk.Read();

        Assert.Equal((said, false), (_talk.LastMessage, _talk.HasMore));
    }

    private static string Text(JsonDocument body, string name) => body.RootElement.GetProperty(name).GetString()!;   // why: a missing text fails the assertion it is read for

    private static string Arrived(string id, string caller, string text) => $$"""{"replyId":"{{id}}","caller":"{{caller}}","text":"{{text}}","at":"{{KnownInstants.Epoch:O}}"}""";

    private static string Uncertain(string id) => $$"""{"availability":"uncertain","pendingReplyId":"{{id}}","reason":"x"}""";

    private string IdOf(int sent)
    {
        using var body = JsonDocument.Parse(_sindri.Sent[sent]);
        return Text(body, "replyId");
    }

    private void Says(string reply, params string[] replies) => _sindri.On(Detail, $$"""{"card":{"version":7},"replies":[{{string.Join(',', replies)}}],"reply":{{reply}}}""");

    private void Answers(string outcome) => _sindri.On(Reply, $$"""{"replyId":"x","outcome":"{{outcome}}"}""");

    private async Task Type(string text)
    {
        await _talk.Read();
        _talk.Draft = text;
    }
}
