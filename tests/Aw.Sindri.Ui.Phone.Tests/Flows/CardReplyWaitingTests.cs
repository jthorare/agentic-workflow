using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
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
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    public CardReplyWaitingTests()
    {
        _http = new HttpClient(_sindri);
        _api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _talk = new CardTalk(_api, static () => RemoteSindri.Address(5000), "card_1", _clock);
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
        var held = _sindri.Hold(Reply);

        var sending = _talk.Send.Run();
        Says(Waits(IdOf(0)));
        held.SetResult();
        await sending;

        Assert.Empty(_talk.Draft);
        Assert.Null(_talk.Note);
        Assert.Equal([Held], Notes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_sentence_stays_for_a_while_when_no_read_names_the_reply_yet(bool readFails)
    {
        Queues();
        await Type("go on");
        if (readFails)
        {
            _sindri.Drop(Detail);
        }

        await _talk.Send.Run();

        Assert.Empty(_talk.Draft);
        Assert.Equal([Held], Notes);
        _clock.Advance(TimeSpan.FromSeconds(14));
        await _talk.Read();
        Assert.Equal([Held], Notes);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await _talk.Read();
        Assert.Empty(Notes);
    }

    [Theory]
    [InlineData("waiting")]
    [InlineData("replies")]
    [InlineData("pendingReplyId")]
    public async Task A_read_that_names_the_reply_takes_over_from_the_answer(string names)
    {
        Queues();
        await Type("go on");
        await _talk.Send.Run();
        Says(Waits(IdOf(0)));
        await _talk.Read();

        Says(names switch { "waiting" => Waits(IdOf(0)), "replies" => Ready, _ => Uncertain(IdOf(0)) }, names == "replies" ? [Arrived(IdOf(0), "go on")] : []);
        await _talk.Read();

        Assert.Equal(names == "waiting" ? [Held] : [], Notes);
    }

    [Fact]
    public async Task Two_waiting_replies_show_the_first_line_of_what_was_typed()
    {
        Queues();
        await Type("Run the tests\nthen push");
        await _talk.Send.Run();
        _talk.Draft = "And tell me";
        await _talk.Send.Run();

        // No read names them yet, so the rows come from the two answers.
        Assert.Equal(["Run the tests", "And tell me"], _talk.Waiting.Select(static w => w.Text), StringComparer.Ordinal);
    }

    // why: VoiceOver reads a row again when it is drawn again
    [Fact]
    public async Task A_read_draws_only_the_sentences_that_are_new()
    {
        Says(Waits("a"));
        await _talk.Read();
        var (list, first) = (_talk.Waiting, _talk.Waiting[0]);

        Says($$"""{"availability":"ready","route":"terminal","target":"t1","waiting":[{"replyId":"a","note":"{{Held}}","text":"go on","from":"phone"},{"replyId":"b","note":"Second","text":"then push","from":"phone"}]}""");
        await _talk.Read();

        Assert.Same(list, _talk.Waiting);
        Assert.Equal(2, _talk.Waiting.Count);
        Assert.Same(first, _talk.Waiting[0]);
    }

    [Fact]
    public async Task A_message_that_was_taken_back_keeps_its_text_and_goes_again_under_a_new_id()
    {
        await Type("go on");
        await _talk.Send.Run();
        Answers("cancelled");
        await _talk.Send.Run();
        Assert.Equal(("go on", CardLabels.TakenBack), (_talk.Draft, _talk.Note));
        Queues();

        await _talk.Send.Run();

        Assert.Equal(IdOf(0), IdOf(1));
        Assert.NotEqual(IdOf(1), IdOf(2), StringComparer.Ordinal);
    }

    [Fact]
    public async Task An_answer_this_app_does_not_know_keeps_the_text_and_its_id_and_says_so()
    {
        await Type("go on");
        await _talk.Send.Run();
        Answers("parked");

        await _talk.Send.Run();
        Assert.Equal(("go on", CardLabels.Unknown), (_talk.Draft, _talk.Note));
        await _talk.Send.Run();

        Assert.Equal([IdOf(0), IdOf(0)], [IdOf(1), IdOf(2)]);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("and tell me", false)]
    [InlineData("", true)]
    [InlineData("and tell me", true)]
    public async Task A_waiting_reply_that_turned_uncertain_gives_its_text_back_at_release(string typed, bool answerLost)
    {
        if (!answerLost)
        {
            Queues();
        }

        await Type("go on");
        Says(Waits(id: null));
        await _talk.Send.Run();
        Says(Waits(IdOf(0)));
        await _talk.Read();
        _talk.Draft = typed;
        Says(Uncertain(IdOf(0)));
        await _talk.Read();
        _sindri.On(Reply + "/release", """{"replyId":"x","outcome":"released"}""");

        await _talk.AskRelease.Run();
        Says(Ready);
        await _talk.Release.Run();

        Assert.Equal(typed.Length == 0 ? ("go on", null) : (typed, "go on"), (_talk.Draft, _talk.Kept));
        Assert.Equal(CardLabels.Released, _talk.Note);
    }

    [Fact]
    public async Task A_kept_text_goes_once_it_is_sent()
    {
        Queues();
        await Type("go on");
        await _talk.Send.Run();
        _talk.Draft = "and tell me";
        Says(Uncertain(IdOf(0)));
        await _talk.Read();
        _sindri.On(Reply + "/release", """{"replyId":"x","outcome":"released"}""");
        await _talk.AskRelease.Run();
        Says(Ready);
        await _talk.Release.Run();

        _talk.Draft = "go on";
        await _talk.Send.Run();

        Assert.Null(_talk.Kept);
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

        Assert.Empty(Notes);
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
        Assert.Equal([Held], Notes);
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
        Assert.Equal([Held], Notes);
    }

    [Fact]
    public async Task What_was_typed_meanwhile_stays()
    {
        Queues();
        await Type("go on");
        var held = _sindri.Hold(Reply);

        var sending = _talk.Send.Run();
        Says(Waits(IdOf(0)));
        _talk.Draft = "and tell me";
        held.SetResult();
        await sending;

        Assert.Equal("and tell me", _talk.Draft);
        Assert.Equal([Held], Notes);
    }

    [Fact]
    public async Task A_read_shows_every_waiting_sentence_as_plain_text_also_after_a_restart()
    {
        Says("""{"availability":"unavailable","reason":"No agent of this card is running.","waiting":[{"replyId":"a","note":"First\u001b[31m\nline","text":"go on","from":"phone"},{"replyId":"b","note":"Second","text":"then push","from":"phone"}]}""");

        await _talk.Read();

        Assert.Equal(["First line", "Second"], Notes);
        Assert.Equal((false, "No agent of this card is running.", false), (_talk.ShowsBox, _talk.Status, _talk.IsBlank));
        var drawn = _talk.Waiting;
        await _talk.Read();
        Assert.Same(drawn, _talk.Waiting);
    }

    [Fact]
    public async Task A_refused_id_gives_the_text_a_new_one_at_the_next_tap()
    {
        await Type("go on");
        await _talk.Send.Run();
        _sindri.On(Reply, """{"title":"SND-WAKE-005","detail":"That reply id was used for another message (fix: send it under a new id)"}""", HttpStatusCode.Conflict);
        await _talk.Send.Run();
        Assert.Equal("go on", _talk.Draft);
        Assert.Contains("Nothing was sent", _talk.Note, StringComparison.Ordinal);
        Queues();

        await _talk.Send.Run();

        Assert.Equal(IdOf(0), IdOf(1));
        Assert.NotEqual(IdOf(1), IdOf(2), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(true, "", false)]
    [InlineData(true, "and tell me", true)]
    [InlineData(false, "", true)]
    [InlineData(false, "and tell me", false)]
    public async Task An_uncertain_reply_that_no_read_names_anymore_gives_its_text_back(bool tappedHere, string typed, bool readFailsBetween)
    {
        await Turns_uncertain("go on", typed);
        if (tappedHere)
        {
            _sindri.Drop(Reply + "/release");
            _sindri.Drop(Detail);
            await _talk.AskRelease.Run();
            await _talk.Release.Run();
        }

        if (readFailsBetween)
        {
            _sindri.Drop(Detail);
            await _talk.Read();
        }

        Says(Ready);
        await _talk.Read();

        Assert.Equal(typed.Length == 0 ? ("go on", null) : (typed, "go on"), (_talk.Draft, _talk.Kept));
        Assert.Equal("Sindri no longer lists your last reply, so it was released here or on the computer. Sindri has no proof that it arrived. Look at the agent's terminal before you send it again.", _talk.Note);
        Queues();
        _talk.Draft = "go on";
        await _talk.Send.Run();
        // why: a tapped release is a POST too, so the last one is the new reply
        Assert.NotEqual(IdOf(0), IdOf(_sindri.Sent.Count - 1), StringComparer.Ordinal);
    }

    // why: after "busy" or "waiting" the gap means that it was delivered
    [Theory]
    [InlineData("busy")]
    [InlineData("waiting")]
    public async Task A_reply_that_was_on_its_way_is_not_given_back(string last)
    {
        await Turns_uncertain("go on", typed: string.Empty);
        Says(string.Equals(last, "busy", StringComparison.Ordinal) ? Busy(IdOf(0)) : Waits(IdOf(0)));
        await _talk.Read();

        Says(Ready);
        await _talk.Read();

        Assert.Equal((string.Empty, null), (_talk.Draft, _talk.Kept));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_row_that_leaves_the_waiting_list_stays_until_the_history_names_it(bool busyBetween, bool expires)
    {
        Queues();
        await Type("go on");
        await _talk.Send.Run();
        Says(Waits(IdOf(0)));
        await _talk.Read();
        if (busyBetween)
        {
            Says(Busy(IdOf(0)));
            await _talk.Read();
            Assert.Equal([Held], Notes);
        }

        // Delivered, and the history is a moment behind.
        Says(Ready);
        await _talk.Read();

        Assert.Equal([Held], Notes);
        _clock.Advance(TimeSpan.FromSeconds(14));
        await _talk.Read();
        Assert.Equal([Held], Notes);
        if (expires)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
        }
        else
        {
            Says(Ready, Arrived(IdOf(0), "go on"));
        }

        await _talk.Read();
        Assert.Empty(Notes);
        Assert.Empty(_talk.Draft);
    }

    [Fact]
    public async Task A_second_released_reply_stands_beside_the_first()
    {
        await Releases("go on", typed: "something else");
        Queues();
        _talk.Draft = "and tell me";
        await _talk.Send.Run();
        _talk.Draft = "something else";
        Says(Uncertain(IdOf(2)));   // the first release is the POST between
        await _talk.Read();
        await _talk.AskRelease.Run();
        Says(Ready);

        await _talk.Release.Run();

        Assert.Equal("go on\n\nand tell me", _talk.Kept);
        _talk.Draft = "go on";
        await _talk.Send.Run();
        Assert.Equal("and tell me", _talk.Kept);
    }

    // why: Sindri can say "uncertain" for a reply whose sending just ended, and the history comes a moment later
    [Theory]
    [InlineData("delivered")]
    [InlineData("sent")]
    public async Task A_delivered_answer_ends_the_doubt_of_an_uncertain_read(string outcome)
    {
        await Type("go on");
        Answers(outcome);
        var held = _sindri.Hold(Reply);
        var sending = _talk.Send.Run();
        Says(Uncertain(IdOf(0)));
        await _talk.Read();

        Says(Ready);
        held.SetResult();
        await sending;

        Assert.Equal((string.Empty, null), (_talk.Draft, _talk.Kept));
        Assert.NotEqual(CardLabels.Released, _talk.Note, StringComparer.Ordinal);
    }

    // why: Sindri names one pending reply, an ordinary one before a queued one
    [Fact]
    public async Task Another_pending_reply_hides_the_uncertain_one_and_does_not_release_it()
    {
        await Turns_uncertain("go on", typed: string.Empty);
        Says(Busy("another"));
        await _talk.Read();
        Assert.Empty(_talk.Draft);

        Says(Ready);
        await _talk.Read();

        Assert.Equal(("go on", "Sindri no longer lists your last reply, so it was released here or on the computer. Sindri has no proof that it arrived. Look at the agent's terminal before you send it again."), (_talk.Draft, _talk.Note));
    }

    // A reply that waited and then turned uncertain, while the box holds what was typed since.
    private async Task Turns_uncertain(string text, string typed)
    {
        Queues();
        await Type(text);
        await _talk.Send.Run();
        _talk.Draft = typed;
        Says(Uncertain(IdOf(0)));
        await _talk.Read();
    }

    private async Task Releases(string text, string typed)
    {
        await Turns_uncertain(text, typed);
        _sindri.On(Reply + "/release", """{"replyId":"x","outcome":"released"}""");
        await _talk.AskRelease.Run();
        Says(Ready);
        await _talk.Release.Run();
    }

    private static string Busy(string id) => $$"""{"availability":"busy","pendingReplyId":"{{id}}"}""";

    private IReadOnlyList<string> Notes => [.. _talk.Waiting.Select(static w => w.Note)];

    private static string Uncertain(string id) => $$"""{"availability":"uncertain","pendingReplyId":"{{id}}","reason":"x"}""";

    private void Answers(string outcome) => _sindri.On(Reply, $$"""{"replyId":"x","outcome":"{{outcome}}"}""");

    private static string Waits(string? id) => $$"""{"availability":"unavailable","waiting":[{"replyId":"{{id ?? "x"}}","note":"{{Held}}","text":"go on","from":"phone"}]}""";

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
