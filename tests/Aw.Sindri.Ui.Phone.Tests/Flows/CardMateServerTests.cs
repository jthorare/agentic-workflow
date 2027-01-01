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

/// <summary>The card page against Sindri as it is on main: the seat with every field of its record (`CardAgentSeat`, which this project may not reference), and a wake call that refuses as not built (an older Sindri refused every `expectSeat` so).</summary>
[Trait("Lane", "unit")]
public sealed class CardMateServerTests : IDisposable
{
    private const string Typed = "fix the red check";
    private const string Working = "The card's agent works. What you send goes in at the end of its turn.";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly CardTalk _talk;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    public CardMateServerTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _talk = new CardTalk(api, static () => RemoteSindri.Address(5000), "card_1", _clock);
        _sindri.On(SeatJson.Reply, """{"replyId":"x","outcome":"delivered"}""");
    }

    public void Dispose() => _http.Dispose();

    // why: an older Sindri refuses a wake with `expectSeat` before it looks the id up, so that refusal has no `kept`
    [Fact]
    public async Task A_wake_refused_as_not_built_leaves_the_text_to_go_out_once_by_the_reply_call_under_a_new_id()
    {
        Holds(SeatJson.Terminal, Live);
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-WAKE-099"), HttpStatusCode.ServiceUnavailable);
        await _talk.Read();
        _talk.Draft = Typed;

        await Send();
        Assert.Equal((Typed, "Nothing was sent: made-up detail."), (_talk.Draft, _talk.Note));
        await Send();
        await Send();
        await Send();

        Assert.Equal((string[])[SeatJson.Wake, SeatJson.Reply], _sindri.Calls.Where(static c => c.StartsWith("POST", StringComparison.Ordinal)), StringComparer.Ordinal);
        Assert.Equal(Typed, Sent(1, "text"));
        Assert.NotEqual(Sent(0, "requestId"), Sent(1, "replyId"), StringComparer.Ordinal);
        Assert.Empty(_talk.Draft);
        Assert.Equal(Working, _talk.Status);
    }

    // why: the run asks just before Send, so one refusal reaches a card whose agent is the same one before and after the answer
    [Fact]
    public async Task A_refusal_for_an_open_question_is_forgotten_once_the_reply_call_can_not_take_text()
    {
        const string Asks = """{"availability":"ready","route":"question","target":"q1","question":"Which one?"}""";
        Holds(SeatJson.Terminal, Live);
        await _talk.Read();
        _talk.Draft = Typed;
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-WAKE-099"), HttpStatusCode.ServiceUnavailable);
        Holds(Asks, Live);
        await Send();
        Holds(SeatJson.Terminal, Live);
        _sindri.On(SeatJson.Wake, SeatJson.Woke("delivered"));
        await _talk.Read();

        Assert.Equal(Working, _talk.Status);
        await Send();

        Assert.Equal((string[])[SeatJson.Wake, SeatJson.Wake], _sindri.Calls.Where(static c => c.StartsWith("POST", StringComparison.Ordinal)), StringComparer.Ordinal);
        Assert.Empty(_talk.Draft);
    }

    [Fact]
    public async Task An_emptied_box_forgets_a_not_built_answer()
    {
        Holds(SeatJson.Terminal, Live);
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-WAKE-099"), HttpStatusCode.ServiceUnavailable);
        await _talk.Read();
        _talk.Draft = Typed;
        await Send();

        _talk.Draft = string.Empty;
        await _talk.Read();

        Assert.Equal(Working, _talk.Status);
    }

    // why: the next read is seconds away, and until then the reply call's target is the destination seen last
    [Fact]
    public async Task Text_typed_into_an_emptied_box_before_a_read_goes_to_the_same_agent_by_the_wake_call()
    {
        Holds(SeatJson.Terminal, Live);
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-WAKE-099"), HttpStatusCode.ServiceUnavailable);
        await _talk.Read();
        _talk.Draft = Typed;
        await Send();
        _sindri.On(SeatJson.Wake, SeatJson.Woke("delivered"));

        _talk.Draft = string.Empty;
        _talk.Draft = "run it again";
        await Send();

        Assert.Equal((string[])[SeatJson.Wake, SeatJson.Wake], _sindri.Calls.Where(static c => c.StartsWith("POST", StringComparison.Ordinal)), StringComparer.Ordinal);
        Assert.Empty(_talk.Draft);
    }

    [Fact]
    public async Task Text_typed_while_the_reply_call_runs_goes_next_by_the_wake_call_with_one_tap()
    {
        Holds(SeatJson.Terminal, Live);
        _sindri.On(SeatJson.Wake, SeatJson.Refusal("SND-WAKE-099"), HttpStatusCode.ServiceUnavailable);
        await _talk.Read();
        _talk.Draft = Typed;
        await Send();
        await Send();
        _sindri.On(SeatJson.Wake, SeatJson.Woke("delivered"));

        var held = _sindri.Hold(SeatJson.Reply);
        var sending = Send();
        _talk.Draft = "and push it";
        held.SetResult();
        await sending;
        await Send();

        Assert.Equal((string[])[SeatJson.Wake, SeatJson.Reply, SeatJson.Wake], _sindri.Calls.Where(static c => c.StartsWith("POST", StringComparison.Ordinal)), StringComparer.Ordinal);
        Assert.Empty(_talk.Draft);
    }

    [Fact]
    public async Task The_seat_as_Sindri_writes_it_for_a_running_agent_sends_by_the_wake_call()
    {
        Holds(SeatJson.Terminal, Seat(waiting: """{"requestId":"w1","text":"run the tests too","source":"phone","at":"2026-12-25T10:00:00+00:00"}"""));

        await _talk.Read();

        Assert.Equal((true, Working), (_talk.ShowsBox, _talk.Status));
        _ = Assert.Single(_talk.Waiting);
    }

    [Fact]
    public async Task An_earlier_message_of_unknown_fate_is_said_without_a_command()
    {
        Holds(SeatJson.Terminal, Seat("none", """{"code":"SND-WAKE-008","detail":"An earlier message to this card may not have arrived.","fix":"sindri board card reply card_1 --release x"}"""));

        await _talk.Read();

        Assert.Equal("Sindri can't tell whether an earlier message reached the agent. Look at the agent's terminal on the computer first.", _talk.Status);
        Assert.False(_talk.CanSend);
    }

    // why: the server says 'none' and SND-WAKE-099 for a card without an agent; the reply part of the card says why there is no box
    [Fact]
    public async Task A_card_without_an_agent_has_no_box_and_says_why()
    {
        const string Seat = """{"generation":0,"occupant":"none","state":"none","route":"none","resumable":false,"queued":0,"waiting":[],"refusal":{"code":"SND-WAKE-099","detail":"No agent of this card runs.","fix":"Start the card's workflow."}}""";
        Holds(SeatJson.NoAgent, Seat);

        await _talk.Read();

        Assert.Equal((false, false, "No agent of this card is running."), (_talk.ShowsBox, _talk.CanSend, _talk.Status));
    }

    private static string Live => Seat();

    private static string Seat(string route = "wake", string? refusal = null, string waiting = "") =>
        $$"""{"generation":1,"occupant":"step","state":"working","route":"{{route}}","resumable":false,"queued":0,"waiting":[{{waiting}}],"refusal":{{refusal ?? "null"}},"provider":"claude-code","model":null,"effort":null,"launch":"LCH-1","run":"run_1","node":"build","terminal":null,"lastTerminal":null,"question":null,"ownerPrompt":null,"recovery":null}""";

    private void Holds(string reply, string seat) => _sindri.On(SeatJson.Detail, SeatJson.Card(reply, seat));

    private string? Sent(int call, string field)
    {
        using var body = JsonDocument.Parse(_sindri.Sent[call]);
        return body.RootElement.GetProperty(field).GetString();
    }

    private Task Send() => _talk.Send.Run().WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken);
}
