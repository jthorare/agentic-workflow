using System.Net;
using System.Text;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>What 'sindri board card reply' advises after an error: what it says about the id is true for that error (#6723).</summary>
public sealed class CliCardReplyAdviceTests : IDisposable
{
    private const string Card = "crd_0123456789abcdef0123456789abcdef";
    private const string Id = "00000000-0000-4000-8000-000000000001";
    private const string Unanswered = "(to try again without sending it twice, add --reply-id " + Id + ")";
    private const string Answered = "(to try again without sending it twice, add --reply-id " + Id + "; if Sindri then says the id is spent, leave it out)";
    private const string LeaveOut = "(to send it again, leave out --reply-id)";
    private const string LookFirst = "(look at the agent's terminal first; to send it again, leave out --reply-id)";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));

    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    // why: a released reply may have arrived, and a refused one never did; a sentence this command doesn't know counts as released
    [Theory, Trait("Lane", "unit")]
    [InlineData("This reply was released without proof of delivery; send it again with a new id.", LookFirst)]
    [InlineData("This reply was released; send it again with a new id.", LookFirst)]
    [InlineData("SND-CLI-003: this reply was refused; send it again with a new id", LeaveOut)]
    public async Task A_spent_id_is_left_out_after_a_look_unless_the_reply_was_refused(string detail, string advice)
    {
        await Reply(HttpStatusCode.BadRequest, Problem("SND-BOARD-013", detail));

        Assert.EndsWith(detail + " " + advice, _error.ToString().TrimEnd(), StringComparison.Ordinal);
    }

    // why: SND-WAKE-005 says what to do itself, and "reply_conflict:" holds another reply
    [Theory, Trait("Lane", "unit")]
    [InlineData("SND-WAKE-005", "That reply id was used for another message (fix: send it under a new id)")]
    [InlineData("SND-CLI-003", "reply_conflict: this reply id was used for another reply; nothing was sent")]
    public async Task An_id_that_holds_another_message_gets_no_advice(string code, string detail)
    {
        await Reply(HttpStatusCode.Conflict, Problem(code, detail));

        Assert.EndsWith(detail, _error.ToString().TrimEnd(), StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_malformed_id_is_not_advised_again(HttpStatusCode status)
    {
        await Reply(status, Problem("SND-CLI-003", "a reply needs a new lower-case UUID"), "nope");

        Assert.DoesNotContain("--reply-id", _error.ToString(), StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(HttpStatusCode.BadRequest, "SND-CLI-003", "reply_conflict")]
    [InlineData(HttpStatusCode.BadRequest, "SND-CLI-003", "The agent's terminal took no input.")]
    [InlineData(HttpStatusCode.Forbidden, "SND-AUTH-002", "not this caller")]
    public async Task After_a_refusal_the_id_may_turn_out_spent(HttpStatusCode status, string code, string detail)
    {
        await Reply(status, Problem(code, detail));

        Assert.EndsWith(detail + " " + Answered, _error.ToString().TrimEnd(), StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(HttpStatusCode.InternalServerError, "the answer was lost")]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"type":"about:blank","title":"SND-API-010","status":503,"detail":"not ready"}""")]
    public async Task Without_an_answer_the_id_is_repeated(HttpStatusCode status, string body)
    {
        await Reply(status, body);

        Assert.EndsWith(Unanswered, _error.ToString().TrimEnd(), StringComparison.Ordinal);
    }

    private static string Problem(string code, string detail) => $$"""{"type":"about:blank","title":"{{code}}","status":409,"detail":"{{detail}}"}""";

    private async Task Reply(HttpStatusCode status, string body, string id = Id)
    {
        var row = new BoardCardRow(BoardCardId.From(Card), BoardId.From("brd_1"), "To Do", "Login times out", "AW-12", PrimaryPr: null, HandsOff: false, Version: 2, KnownInstants.Epoch,
            new BoardCardSource(BoardCardSource.Linear, "6f1c2a34-0b5d-4c8e-9a71-2d3e4f5a6b7c", "acme"));
        var read = new GetBoardCardResponse(new AsOf(5, 5, KnownInstants.Epoch, Rebuilding: false, Stalled: false), row, [], []);
        var api = new RoutedApi()
            .OnRaw("/sindri/board-cards/" + Card, HttpStatusCode.OK, Encoding.UTF8.GetString(AwJson.Serialize(read, SliceHarness.Json)))
            .OnPostRaw($"/sindri/boards/cards/{Card}/reply", status, body);
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);

        var code = await new BoardVerbs(client, new Output(_out, _error, SliceHarness.Json)).Run(["card", "reply", Card, "--text", "go on", "--reply-id", id], TestContext.Current.CancellationToken);

        Assert.NotEqual(0, code);
        _ = Assert.Single(api.Calls, static c => string.Equals(c.Method, "POST", StringComparison.Ordinal));
    }
}
