using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A waiting reply shows its text and sender and can be taken back; a reply can wait for an agent that can be resumed (#6386).</summary>
[Trait("Lane", "unit")]
public sealed class CardReplyTakeBackTests : IDisposable
{
    private const string Detail = "GET /sindri/board-cards/card_1";
    private const string Reply = "POST /sindri/boards/cards/card_1/reply";
    private const string Cancel = "POST /sindri/agents/wake/cancel";
    private const string Ready = """{"availability":"ready","route":"terminal","target":"t1"}""";
    private const string Held = "Your message is waiting and goes in when the agent takes it.";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly CardTalk _talk;
    private readonly SindriApiClient _api;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    public CardReplyTakeBackTests()
    {
        _http = new HttpClient(_sindri);
        _api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _talk = new CardTalk(_api, static () => RemoteSindri.Address(5000), "card_1", _clock);
        Says(Ready);
    }

    public void Dispose() => _http.Dispose();

    [Theory]
    [InlineData("phone", null)]
    [InlineData("", null)]
    [InlineData("owner", CardLabels.FromComputer)]
    [InlineData("session:claude-code/a\\u001b[31m\\nb", "From session:claude-code/a b")]
    public async Task A_waiting_row_shows_the_computers_text_and_who_else_sent_it(string from, string? shown)
    {
        await Queue("typed here");

        Says(Waits(IdOf(0), "Run\\u001b[31m\\nthe tests", from));
        await _talk.Read();

        var row = Assert.Single(_talk.Waiting);
        Assert.Equal(("Run the tests", shown), (row.Text, row.From));
    }

    [Fact]
    public async Task The_computers_text_wins_over_the_line_this_phone_remembers()
    {
        await Queue("typed here");

        Says(Waits(IdOf(0), "what the computer holds", "phone"));
        await _talk.Read();

        Assert.Equal("what the computer holds", Assert.Single(_talk.Waiting).Text);
    }

    [Fact]
    public async Task A_cut_text_says_that_it_goes_on()
    {
        Says(Waits("a", new string('x', 80), "owner"));

        await _talk.Read();

        Assert.Equal(new string('x', 80) + "…", Assert.Single(_talk.Waiting).Text);
    }

    [Theory]
    [InlineData("", "go on\nand then push", null)]
    [InlineData("something else", "something else", "go on\nand then push")]
    public async Task Take_back_returns_the_whole_text(string typed, string box, string? beside)
    {
        await Waiting("go on\nand then push");
        _talk.Draft = typed;
        Answers("cancelled", "go on\nand then push");

        await TakeBack();

        using var body = JsonDocument.Parse(_sindri.Sent[^1]);
        Assert.Equal(IdOf(0), body.RootElement.GetProperty("requestId").GetString());
        Assert.Equal((box, beside, CardLabels.TookBack), (_talk.Draft, _talk.Kept, _talk.Note));
        Assert.Empty(_talk.Waiting);
        Assert.True(_talk.ShowsBox);
    }

    // why: the answer to a take back holds the whole message (CancelCardWakeResponse.Text), so the start a read tells is enough to offer it
    [Theory]
    [InlineData(79)]
    [InlineData(80)]
    public async Task A_text_this_phone_holds_only_the_start_of_comes_back_whole(int length)
    {
        var whole = new string('x', 200);
        Says(Waits("a", new string('x', length), "owner"));
        await _talk.Read();
        _sindri.On(Cancel, $$"""{"requestId":"a","card":"card_1","outcome":"cancelled","text":"{{whole}}"}""");

        Assert.True(Assert.Single(_talk.Waiting).CanTakeBack);
        await TakeBack();

        _ = Assert.Single(_sindri.Sent);
        Assert.Contains(whole, _talk.Kept, StringComparison.Ordinal);
        Assert.Equal(CardLabels.TookBack, _talk.Note);
    }

    // why: Sindri stores a text redacted, so its copy would send the redacted words the second time
    [Fact]
    public async Task A_text_of_this_phone_comes_back_as_it_was_typed()
    {
        await Waiting("go on with token abc");
        Answers("cancelled", "go on with token [redacted]");

        await TakeBack();

        Assert.Equal(("go on with token abc", null), (_talk.Draft, _talk.Kept));
    }

    // why: docs/teams/linux/seams.md, "Take back" shows only on rows of the owner and the phone
    [Theory]
    [InlineData("phone", true)]
    [InlineData("", true)]
    [InlineData("owner", true)]
    [InlineData("session:claude-code/a", false)]
    [InlineData("workflow:run_1", false)]
    public async Task Only_a_row_of_the_owner_or_the_phone_can_be_taken_back(string from, bool shown)
    {
        Says(Waits("a", "rebase first", from));

        await _talk.Read();

        Assert.Equal(shown, Assert.Single(_talk.Waiting).CanTakeBack);
    }

    // The two refusals of SqliteCardWakes.Cancel, with Sindri's own sentences.
    [Theory]
    [InlineData("SND-WAKE-014", HttpStatusCode.NotFound, "No message with that request id", "Not taken back. No message with that request id")]
    [InlineData("SND-WAKE-013", HttpStatusCode.Conflict, "That message is sent already", CardLabels.OnItsWay)]
    public async Task A_refused_take_back_of_a_text_this_phone_does_not_hold_says_why_and_the_row_stays(string code, HttpStatusCode status, string detail, string words)
    {
        Says(Waits("a", new string('x', 80), "owner"));
        await _talk.Read();
        _sindri.On(Cancel, $$"""{"type":"about:blank","title":"{{code}}","detail":"{{detail}}"}""", status);

        await TakeBack();

        Assert.Equal(words, _talk.Note);
        Assert.Equal("a", Assert.Single(_talk.Waiting).Id);
        Assert.Null(_talk.Kept);
    }

    // A reply waits for an agent that ended. Sindri says so in its own words; the reply can be taken back and a new one isn't blocked.
    [Theory]
    [InlineData("""{"availability":"ready","route":"terminal","target":"t2","waiting":[{"replyId":"a","note":"Another agent works on this card now. Send it to that one, or take it back.","text":"rebase first","from":"phone"}]}""", "Another agent works on this card now. Send it to that one, or take it back.", "t2")]
    [InlineData("""{"availability":"unavailable","reason":"No agent of this card is running.","canWait":true,"target":"t9","waiting":[{"replyId":"a","note":"Waiting, no agent runs. You can take the message back.","text":"rebase first","from":"phone"}]}""", "Waiting, no agent runs. You can take the message back.", "t9")]
    public async Task A_reply_whose_agent_ended_keeps_waiting_and_a_new_reply_goes_out(string state, string note, string target)
    {
        Says(state);
        _sindri.On(Reply, $$"""{"replyId":"x","outcome":"queued","note":"{{Held}}"}""");

        await _talk.Read();
        var row = Assert.Single(_talk.Waiting);
        Assert.Equal((note, true, true), (row.Note, row.CanTakeBack, _talk.ShowsBox));
        _talk.Draft = "a new one";
        Assert.True(_talk.CanSend);
        await _talk.Send.Run().WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken);

        using var body = JsonDocument.Parse(Assert.Single(_sindri.Sent));
        Assert.Equal(target, body.RootElement.GetProperty("expectedTarget").GetString());
        Assert.Contains(_talk.Waiting, static w => string.Equals(w.Id, "a", StringComparison.Ordinal));
        Answers("cancelled");
        await _talk.Waiting.First(static w => string.Equals(w.Id, "a", StringComparison.Ordinal)).TakeBack.Run().WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken);
        Assert.Equal(CardLabels.TookBack, _talk.Note);
    }

    [Theory]
    [InlineData("phone")]
    [InlineData("owner")]
    public async Task A_short_text_this_phone_does_not_hold_is_offered_beside_the_box(string from)
    {
        Says(Waits("a", "rebase first", from));
        await _talk.Read();
        Answers("cancelled", "rebase first");
        Says(Ready);

        Assert.True(_talk.Waiting[0].CanTakeBack);
        await TakeBack();

        Assert.Equal((string.Empty, "rebase first"), (_talk.Draft, _talk.Kept));
    }

    [Fact]
    public async Task The_text_in_the_answer_of_a_take_back_is_used()
    {
        Says(Waits("a", "rebase", "owner"));
        await _talk.Read();
        _sindri.On(Cancel, """{"requestId":"a","outcome":"cancelled","text":"rebase first\nthen push"}""");
        Says(Ready);

        await TakeBack();

        Assert.Equal("rebase first\nthen push", _talk.Kept);
    }

    [Fact]
    public async Task A_second_tap_asks_only_once()
    {
        await Waiting("go on");
        Answers("cancelled");
        var held = _sindri.Hold(Cancel);
        var row = _talk.Waiting[0];

        var first = row.TakeBack.Run();
        await row.TakeBack.Run();
        held.SetResult();
        await first;

        Assert.Equal(2, _sindri.Sent.Count);   // the reply and one take back
        Assert.Equal(("go on", null), (_talk.Draft, _talk.Kept));
    }

    // why: two reads that overlap both ask again about a lost take back
    [Fact]
    public async Task A_second_answer_changes_nothing()
    {
        await Waiting("go on");
        _sindri.Drop(Detail);
        await TakeBack();
        Says(Ready);
        Refuses("SND-WAKE-013");
        var held = _sindri.Hold(Cancel);
        var slow = _talk.Read();
        Answers("cancelled");
        await _talk.Read();

        held.SetResult();
        await slow.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.Equal(("go on", null, CardLabels.TookBack), (_talk.Draft, _talk.Kept, _talk.Note));
        Assert.Empty(_talk.Waiting);
    }

    [Fact]
    public async Task A_take_back_under_way_leaves_the_next_cards_page_alone()
    {
        const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress"],"autoMove":false}""";
        const string Cards = """{"card":{"id":"card_1","column":"In Progress","title":"First","version":1}},{"card":{"id":"card_2","column":"In Progress","title":"Second","version":1}}""";
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{{{Cards}}}],"prOnly":[],"leftBehind":0}}""");
        _sindri.On("GET /sindri/board-cards/card_2", $$"""{"card":{"version":1},"replies":[],"reply":{{Ready}}}""");
        Says(Waits("a", "go on", "owner"));
        var tab = new BoardsViewModel(_api, static () => RemoteSindri.Address(5000), doors: null, _clock);
        await tab.Load();
        var first = await Picked(tab, "card_1");
        Answers("cancelled");
        var held = _sindri.Hold(Cancel);
        var taking = first.Waiting[0].TakeBack.Run();

        var next = await Picked(tab, "card_2");
        Says(Ready);
        held.SetResult();
        await taking.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.Equal((string.Empty, null, null), (next.Draft, next.Note, next.Kept));
        var back = await Picked(tab, "card_1");
        Assert.Equal(("go on", CardLabels.TookBack), (back.Kept, back.Note));
    }

    // why: "already sent" also answers for a reply that was released on the computer, and for one the history names late
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_row_that_stays_on_no_list_keeps_its_text_beside_the_box(bool arrivesLate)
    {
        await Going("go on");

        _clock.Advance(TimeSpan.FromSeconds(15));
        await _talk.Read();

        Assert.Equal((string.Empty, "go on", CardLabels.NotKnown), (_talk.Draft, _talk.Kept, _talk.Note));
        Assert.Empty(_talk.Waiting);
        if (arrivesLate)
        {
            Says(Ready, Arrived(IdOf(0), "go on"));
            await _talk.Read();
            Assert.Equal((string.Empty, null, CardLabels.Delivered), (_talk.Draft, _talk.Kept, _talk.Note));
        }
    }

    [Fact]
    public async Task Another_pending_reply_keeps_the_row()
    {
        await Going("go on");
        Says("""{"availability":"busy","pendingReplyId":"another"}""");
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _talk.Read();

        Assert.Equal((null, 1), (_talk.Kept, _talk.Waiting.Count));
        Says(Ready);
        await _talk.Read();
        Assert.Equal((null, 1), (_talk.Kept, _talk.Waiting.Count));
    }

    [Fact]
    public async Task A_short_text_of_the_computer_stays_when_its_row_goes()
    {
        Says(Waits("a", "rebase first", "owner"));
        await _talk.Read();
        Refuses("SND-WAKE-013");
        Says(Ready);
        await TakeBack();

        _clock.Advance(TimeSpan.FromSeconds(15));
        await _talk.Read();

        Assert.Equal((string.Empty, "rebase first"), (_talk.Draft, _talk.Kept));
        Assert.Empty(_talk.Waiting);
    }

    [Fact]
    public async Task A_message_already_on_its_way_stays_until_a_read_names_it()
    {
        await Waiting("go on");
        Refuses("SND-WAKE-013");
        Says(Ready);

        await TakeBack();
        _clock.Advance(TimeSpan.FromSeconds(14));
        await _talk.Read();

        Assert.Equal((string.Empty, null, CardLabels.OnItsWay), (_talk.Draft, _talk.Kept, _talk.Note));
        _ = Assert.Single(_talk.Waiting);
        Says(Ready, Arrived(IdOf(0), "go on"));
        await _talk.Read();
        Assert.Empty(_talk.Waiting);
        Assert.Empty(_talk.Draft);
    }

    [Fact]
    public async Task Another_refusal_keeps_the_row_and_says_why()
    {
        await Waiting("go on");
        Refuses("SND-WAKE-099");

        await TakeBack();

        Assert.StartsWith("Not taken back.", _talk.Note, StringComparison.Ordinal);
        _ = Assert.Single(_talk.Waiting);
        Assert.Empty(_talk.Draft);
    }

    [Theory]
    [InlineData("waiting", CardLabels.StillWaits, 1)]
    [InlineData("replies", CardLabels.OnItsWay, 0)]
    public async Task A_lost_answer_is_decided_by_the_next_read(string names, string note, int rows)
    {
        await Waiting("go on");
        _sindri.Drop(Detail);
        await TakeBack();
        Assert.Equal(CardLabels.TakeBackNoAnswer, _talk.Note);

        Says(names == "waiting" ? Waits(IdOf(0), "go on", "phone") : Ready, names == "replies" ? [Arrived(IdOf(0), "go on")] : []);
        await _talk.Read();

        Assert.Equal((string.Empty, null, note, rows), (_talk.Draft, _talk.Kept, _talk.Note, _talk.Waiting.Count));
        Assert.Equal(2, _sindri.Sent.Count);   // the reply and one take back
    }

    // why: a delivered reply leaves the list before the history names it, so a gap proves nothing: Sindri is asked again, which sends no message
    [Theory]
    [InlineData("cancelled", "go on", CardLabels.TookBack, 0)]
    [InlineData("SND-WAKE-013", "", CardLabels.OnItsWay, 1)]
    public async Task A_lost_answer_that_no_read_names_is_asked_again(string answer, string box, string note, int rows)
    {
        await Waiting("go on");
        _sindri.Drop(Detail);
        await TakeBack();
        if (answer == "cancelled")
        {
            Answers(answer);
        }
        else
        {
            Refuses(answer);
        }

        Says(Ready);
        await _talk.Read();

        Assert.Equal((box, note, rows), (_talk.Draft, _talk.Note, _talk.Waiting.Count));
    }

    [Fact]
    public async Task While_nothing_answers_the_row_and_the_text_stay()
    {
        await Waiting("go on");
        Says(Ready);
        await TakeBack();
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _talk.Read();

        Assert.Equal((string.Empty, CardLabels.TakeBackNoAnswer, 1), (_talk.Draft, _talk.Note, _talk.Waiting.Count));
        Answers("cancelled");
        await _talk.Read();
        Assert.Equal(("go on", 0), (_talk.Draft, _talk.Waiting.Count));
    }

    [Fact]
    public async Task A_stopped_agent_that_can_be_resumed_takes_a_message_that_waits()
    {
        Says("""{"availability":"unavailable","reason":"No agent of this card is running.","canWait":true,"target":"t9"}""");
        _sindri.On(Reply, $$"""{"replyId":"x","outcome":"queued","note":"{{Held}}"}""");

        await _talk.Read();
        Assert.Equal((true, CardLabels.CanWait), (_talk.ShowsBox, _talk.Status));
        _talk.Draft = "go on";
        Assert.True(_talk.CanSend);
        await _talk.Send.Run();

        using var body = JsonDocument.Parse(Assert.Single(_sindri.Sent));
        Assert.Equal("t9", body.RootElement.GetProperty("expectedTarget").GetString());
        Assert.Equal(["queued"], body.RootElement.GetProperty("accepts").EnumerateArray().Select(static a => a.GetString()), StringComparer.Ordinal);
        Assert.Empty(_talk.Draft);
    }

    // why: the text was meant for the agent it was first sent to, not for the one on the card when it comes back
    [Fact]
    public async Task A_taken_back_text_asks_before_it_goes_to_another_agent()
    {
        await Waiting("go on");
        Says(Ready.Replace("t1", "t2", StringComparison.Ordinal));
        await _talk.Read();
        Answers("cancelled");
        await TakeBack();
        var sent = _sindri.Sent.Count;

        await _talk.Send.Run();

        Assert.Equal(("go on", CardLabels.TapAgain, sent), (_talk.Draft, _talk.Note, _sindri.Sent.Count));
        await _talk.Send.Run();
        using var body = JsonDocument.Parse(_sindri.Sent[^1]);
        Assert.Equal("t2", body.RootElement.GetProperty("expectedTarget").GetString());
    }

    [Theory]
    [InlineData("""{"availability":"unavailable","reason":"No agent of this card is running."}""")]
    [InlineData("""{"availability":"busy","pendingReplyId":"another"}""")]
    [InlineData("""{"availability":"uncertain","pendingReplyId":"another"}""")]
    public async Task A_text_typed_while_no_agent_was_seen_asks_once_when_one_appears(string first)
    {
        Says(first);
        await _talk.Read();
        _talk.Draft = "go on";
        Says(Ready);
        await _talk.Read();

        await _talk.Send.Run();

        Assert.Equal(("go on", CardLabels.TapAgainUnseen, 0), (_talk.Draft, _talk.Note, _sindri.Sent.Count));
        Assert.Equal("You wrote this before the card showed its agent. Tap Send again to send it to this agent.", _talk.Note);
        Assert.NotEqual(CardLabels.AnotherAgent, _talk.Status, StringComparer.Ordinal);
        await _talk.Send.Run();
        _ = Assert.Single(_sindri.Sent);
    }

    [Fact]
    public async Task The_ask_about_an_unseen_agent_goes_with_the_emptied_box()
    {
        Says("""{"availability":"unavailable","reason":"No agent of this card is running."}""");
        await _talk.Read();
        _talk.Draft = "go on";
        Says(Ready);
        await _talk.Read();
        await _talk.Send.Run();

        _talk.Draft = string.Empty;

        Assert.Null(_talk.Note);
    }

    // A take back whose answer got lost, then "already sent", and a row that no read names.
    private async Task Going(string text)
    {
        await Waiting(text);
        _sindri.Drop(Detail);
        await TakeBack();
        Refuses("SND-WAKE-013");
        Says(Ready);
        await _talk.Read();
        await _talk.Read();   // the first read after that answer starts the wait
    }

    private static async Task<CardTalk> Picked(BoardsViewModel tab, string card)
    {
        tab.Panes.Pick(card);
        await tab.Reading.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken);
        return Assert.IsType<PhoneBoardCard>(Assert.Single(tab.Panes.Beside)).Talk!;
    }

    private static string Waits(string id, string text, string from) =>
        $$"""{"availability":"unavailable","waiting":[{"replyId":"{{id}}","note":"{{Held}}","text":"{{text.Replace("\n", "\\n", StringComparison.Ordinal)}}","from":"{{from}}"}]}""";

    private static string Arrived(string id, string text) => $$"""{"replyId":"{{id}}","caller":"human:app","text":"{{text}}","at":"{{KnownInstants.Epoch:O}}"}""";

    private string IdOf(int sent)
    {
        using var body = JsonDocument.Parse(_sindri.Sent[sent]);
        return body.RootElement.GetProperty("replyId").GetString()!;   // why: a missing id fails the assertion it is read for
    }

    private void Says(string reply, params string[] replies) => _sindri.On(Detail, $$"""{"card":{"version":7},"replies":[{{string.Join(',', replies)}}],"reply":{{reply}}}""");

    // Sindri tells the stored text with "cancelled" only.
    private void Answers(string outcome, string text = "go on")
    {
        var stored = outcome == "cancelled" ? $",\"text\":{JsonSerializer.Serialize(text)}" : string.Empty;
        _sindri.On(Cancel, $$"""{"requestId":"x","card":"card_1","outcome":"{{outcome}}"{{stored}}}""");
    }

    private void Refuses(string code) => _sindri.On(Cancel, $$"""{"title":"{{code}}","detail":"refused"}""", HttpStatusCode.Conflict);

    private async Task Queue(string text)
    {
        _sindri.On(Reply, $$"""{"replyId":"x","outcome":"queued","note":"{{Held}}"}""");
        await _talk.Read();
        _talk.Draft = text;
        await _talk.Send.Run();
    }

    // A reply of this phone that the card's read lists as waiting.
    private async Task Waiting(string text)
    {
        await Queue(text);
        Says(Waits(IdOf(0), "go on", "phone"));
        await _talk.Read();
    }

    private Task TakeBack() => _talk.Waiting[0].TakeBack.Run().WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken);
}
