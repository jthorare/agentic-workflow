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

/// <summary>A reply goes to the agent it was typed for, and a lost one keeps its id until a read says what became of it.</summary>
[Trait("Lane", "unit")]
public sealed class CardReplyFateTests : IDisposable
{
    private const string Reply = "POST /sindri/boards/cards/card_1/reply";
    private const string Unread = """{"title":"PHONE-KEY-UNREAD","detail":"This phone couldn't read its key, so nothing was sent."}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly CardTalk _talk;

    public CardReplyFateTests()
    {
        _http = new HttpClient(_sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        _talk = new CardTalk(api, static () => RemoteSindri.Address(5000), "card_1", clock);
        Works("t1");
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task A_text_typed_for_one_agent_goes_to_the_next_one_only_after_a_second_tap()
    {
        await Type("Yes, delete it");
        Works("t2");
        await _talk.Read();
        Assert.Equal("Another agent works on this card now. Check your text before you send it.", _talk.Status);
        Answers("delivered");

        await _talk.Send.Run();
        Assert.Empty(_sindri.Sent);
        Assert.Equal("Yes, delete it", _talk.Draft);

        await _talk.Send.Run();
        Assert.Equal("t2", Sent(0, "expectedTarget"));
        Assert.Empty(_talk.Draft);
    }

    [Theory]
    [InlineData("""{"availability":"busy"}""")]
    [InlineData("""{"availability":"unavailable","reason":"No agent of this card is running."}""")]
    [InlineData("""{"availability":"ready","route":"question","target":"q1","question":"Go on?"}""")]
    public async Task The_same_agent_after_a_read_without_one_is_no_other_agent(string between)
    {
        await Type("Ship it");
        Says(between);
        await _talk.Read();
        Assert.False(_talk.CanSend);
        Works("t1");
        await _talk.Read();
        Assert.Equal((true, CardLabels.ToTerminal), (_talk.CanSend, _talk.Status));
        Answers("delivered");

        await _talk.Send.Run();

        Assert.Equal("t1", Sent(0, "expectedTarget"));
    }

    [Fact]
    public async Task A_text_that_waited_for_an_agent_is_not_sent_to_the_next_one_by_one_tap()
    {
        await Type("Yes, delete it");
        Says("""{"availability":"unavailable","reason":"No agent of this card is running."}""");
        await _talk.Read();
        Works("t2");
        await _talk.Read();
        Assert.Equal("Another agent works on this card now. Check your text before you send it.", _talk.Status);
        Answers("delivered");

        await _talk.Send.Run();
        Assert.Empty(_sindri.Sent);

        await _talk.Send.Run();
        Assert.Equal("t2", Sent(0, "expectedTarget"));
    }

    [Fact]
    public async Task A_lost_reply_goes_to_another_agent_only_after_a_second_tap_and_under_a_new_id()
    {
        await Type("Yes, delete it");
        await _talk.Send.Run();
        Works("t2");
        await _talk.Read();

        await _talk.Send.Run();
        _ = Assert.Single(_sindri.Sent);

        await _talk.Send.Run();
        Assert.Equal(("t1", "t2"), (Sent(0, "expectedTarget"), Sent(1, "expectedTarget")));
        Assert.NotEqual(Sent(0, "replyId"), Sent(1, "replyId"), StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_ask_for_a_second_tap_goes_when_the_agent_it_names_is_gone()
    {
        await Type("Yes, delete it");
        Works("t2");
        await _talk.Read();
        await _talk.Send.Run();
        Assert.Equal(CardLabels.TapAgain, _talk.Note);
        Says("""{"availability":"unavailable","reason":"No agent of this card is running."}""");

        await _talk.Read();

        Assert.Null(_talk.Note);
    }

    [Fact]
    public async Task The_ask_for_a_second_tap_goes_when_the_box_is_emptied()
    {
        await Type("Yes, delete it");
        Works("t2");
        await _talk.Read();
        await _talk.Send.Run();

        _talk.Draft = string.Empty;
        _talk.Draft = "Stop";

        Assert.Null(_talk.Note);
    }

    [Fact]
    public async Task A_new_text_is_typed_for_the_agent_that_works_now()
    {
        await Type("Ship it");
        _talk.Draft = string.Empty;
        Works("t2");
        await Type("Stop");
        Answers("delivered");

        await _talk.Send.Run();

        Assert.Equal("t2", Sent(0, "expectedTarget"));
    }

    [Fact]
    public async Task A_lost_reply_that_is_then_refused_is_still_found_in_the_history()
    {
        await Type("Ship it");
        _sindri.Drop("GET /sindri/board-cards/card_1");
        await _talk.Send.Run();
        _sindri.On(Reply, Unread, HttpStatusCode.Forbidden);
        await _talk.Send.Run();
        Assert.Equal(Sent(0, "replyId"), Sent(1, "replyId"));

        Works("t1", Sent(0, "replyId"));
        await _talk.Read();

        Assert.Empty(_talk.Draft);
        await _talk.Send.Run();
        Assert.Equal(2, _sindri.Sent.Count);
    }

    [Fact]
    public async Task A_lost_reply_gets_a_new_id_once_Sindri_has_ruled_on_the_old_one()
    {
        await Type("Ship it");
        await _talk.Send.Run();
        _sindri.On(Reply, """{"title":"SND-BOARD-013","detail":"x: this reply was refused; send it again with a new id"}""", HttpStatusCode.BadRequest);
        await _talk.Send.Run();

        await _talk.Send.Run();

        Assert.Equal(Sent(0, "replyId"), Sent(1, "replyId"));
        Assert.NotEqual(Sent(1, "replyId"), Sent(2, "replyId"), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("SND-BOARD-013", "Refused.", true)]
    [InlineData("SND-CLI-003", "This reply was released; send it again with a new id.", true)]
    [InlineData("SND-CLI-003", "Nothing was sent.", false)]
    public async Task A_lost_reply_gets_a_new_id_by_the_code_or_by_the_words_of_an_older_Sindri(string code, string detail, bool ruled)
    {
        await Type("Ship it");
        await _talk.Send.Run();
        Refuses(detail, code);
        await _talk.Send.Run();
        Assert.Equal(ruled, string.Equals(_talk.Note, "Sindri refused or released this reply before. Send it again.", StringComparison.Ordinal));

        await _talk.Send.Run();

        Assert.Equal(ruled, !string.Equals(Sent(1, "replyId"), Sent(2, "replyId"), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("SND-CLI-003", "stale_target: where this reply goes has changed; nothing was sent (fix: read the card again)")]
    [InlineData("SND-CLI-003", "reply_conflict: this reply id was used for another reply; nothing was sent")]
    [InlineData("PHONE-KEY-UNREAD", "This phone couldn't read its key, so nothing was sent.")]
    public async Task A_lost_reply_keeps_its_id_through_a_refusal_and_a_read_without_it(string code, string detail)
    {
        await Type("Ship it");
        await _talk.Send.Run();
        Refuses(detail, code);
        await _talk.Send.Run();
        await _talk.Read();

        await _talk.Send.Run();

        Assert.Equal(3, _sindri.Sent.Count);
        Assert.Equal([Sent(0, "replyId"), Sent(0, "replyId")], [Sent(1, "replyId"), Sent(2, "replyId")]);
    }

    [Fact]
    public async Task A_lost_reply_that_is_rejected_gets_its_new_id_only_after_Sindri_says_so()
    {
        await Type("Ship it");
        await _talk.Send.Run();
        Refuses("The agent's terminal took no input.");
        await _talk.Send.Run();
        Refuses("SND-X-001: this reply was refused; send it again with a new id", "SND-BOARD-013");
        await _talk.Send.Run();
        Answers("delivered");

        await _talk.Send.Run();

        Assert.Equal([Sent(0, "replyId"), Sent(0, "replyId")], [Sent(1, "replyId"), Sent(2, "replyId")]);
        Assert.NotEqual(Sent(0, "replyId"), Sent(3, "replyId"), StringComparer.Ordinal);
        Assert.Empty(_talk.Draft);
    }

    [Fact]
    public async Task A_read_during_the_next_send_of_a_refused_reply_does_not_let_go_of_its_id()
    {
        const string Detail = "GET /sindri/board-cards/card_1";
        await Type("Ship it");
        await _talk.Send.Run();
        _sindri.On(Reply, Unread, HttpStatusCode.Forbidden);
        _sindri.Drop(Detail);
        await _talk.Send.Run();
        Answers("delivered");
        var held = _sindri.Hold(Reply);
        var sending = _talk.Send.Run();
        Works("t1");
        await _talk.Read();

        held.SetResult();
        await sending;

        Assert.Equal((string.Empty, CardLabels.Delivered), (_talk.Draft, _talk.Note));
        await _talk.Send.Run();
        Assert.Equal(3, _sindri.Sent.Count);
        Assert.Equal(Sent(0, "replyId"), Sent(2, "replyId"));
    }

    [Fact]
    public async Task A_text_begun_while_no_reply_can_go_out_is_meant_for_the_agent_seen_last()
    {
        await _talk.Read();
        Says("""{"availability":"busy"}""");
        await Type("Yes, delete it");
        Works("t2");
        await _talk.Read();
        Answers("delivered");

        await _talk.Send.Run();

        Assert.Empty(_sindri.Sent);
        Assert.Equal("Yes, delete it", _talk.Draft);
    }

    [Theory]
    [InlineData("""{"availability":"busy"}""")]
    [InlineData("""{"availability":"uncertain","reason":"x"}""")]
    [InlineData("""{"availability":"unavailable","reason":"No agent of this card is running."}""")]
    public async Task A_text_typed_before_any_agent_showed_is_not_sent_by_one_tap(string first)
    {
        Says(first);
        await Type("Yes, delete it");
        Works("t1");
        await _talk.Read();
        Answers("delivered");

        await _talk.Send.Run();

        Assert.Empty(_sindri.Sent);
        Assert.Equal("Yes, delete it", _talk.Draft);
    }

    [Theory]
    [InlineData("SND-X-001: this reply was refused; send it again with a new id")]
    [InlineData("This reply was released without proof of delivery; send it again with a new id.")]
    public async Task Nobody_is_asked_for_an_id(string detail)
    {
        await Type("Ship it");
        _sindri.On(Reply, $$"""{"title":"SND-BOARD-013","detail":"{{detail}}"}""", HttpStatusCode.BadRequest);

        await _talk.Send.Run();

        Assert.DoesNotContain("new id", _talk.Note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reply_found_while_its_answer_is_awaited_stays_arrived_when_the_answer_gets_lost()
    {
        await Type("Ship it");
        var held = _sindri.Hold(Reply);
        var sending = _talk.Send.Run();
        Works("t1", Sent(0, "replyId"));
        await _talk.Read();
        Assert.Empty(_talk.Draft);

        held.SetResult();
        await sending;

        Assert.Equal((string.Empty, CardLabels.Delivered), (_talk.Draft, _talk.Note));
    }

    [Theory]
    [InlineData("stale_target: where this reply goes has changed; nothing was sent (fix: read the card again)")]
    [InlineData("stale_card")]
    [InlineData("target_busy")]
    [InlineData("reply_conflict: this reply id was used for another reply; nothing was sent")]
    public async Task A_refusal_reads_as_a_sentence(string detail)
    {
        await Type("Ship it");
        _sindri.On(Reply, $$"""{"title":"SND-CLI-003","detail":"{{detail}}"}""", HttpStatusCode.BadRequest);

        await _talk.Send.Run();

        Assert.NotNull(_talk.Note);
        Assert.DoesNotContain('_', _talk.Note);
        Assert.Contains("nothing was sent", _talk.Note, StringComparison.OrdinalIgnoreCase);
    }

    private string Sent(int at, string name)
    {
        using var body = JsonDocument.Parse(_sindri.Sent[at]);
        return body.RootElement.GetProperty(name).GetString()!;   // why: a missing text fails the assertion it is read for
    }

    private void Works(string target, string? arrived = null) => Says($$"""{"availability":"ready","route":"terminal","target":"{{target}}"}""", arrived);

    private void Says(string reply, string? arrived = null) => _sindri.On("GET /sindri/board-cards/card_1", $$"""
        {"card":{"version":7},"replies":[{{(arrived is null ? string.Empty : $$"""{"replyId":"{{arrived}}","caller":"human:app","text":"Ship it","at":"{{KnownInstants.Epoch:O}}"}""")}}],"reply":{{reply}}}
        """.ReplaceLineEndings(string.Empty));

    private void Answers(string outcome) => _sindri.On(Reply, $$"""{"replyId":"x","outcome":"{{outcome}}"}""");

    private void Refuses(string detail, string code = "SND-CLI-003") => _sindri.On(Reply, $$"""{"title":"{{code}}","detail":"{{detail}}"}""", HttpStatusCode.BadRequest);

    private async Task Type(string text)
    {
        await _talk.Read();
        _talk.Draft = text;
    }
}
