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

/// <summary>What 'sindri board card reply' advises after an error: the same id only where it can still work or the request may have arrived (#6723).</summary>
public sealed class CliCardReplyAdviceTests : IDisposable
{
    private const string Card = "crd_0123456789abcdef0123456789abcdef";
    private const string Id = "00000000-0000-4000-8000-000000000001";
    private const string SameId = "(to try again without sending it twice, add --reply-id " + Id + ")";
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));

    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("SND-BOARD-013", "This reply was released without proof of delivery; send it again with a new id.")]
    [InlineData("SND-WAKE-005", "That reply id was used for another message (fix: send it under a new id)")]
    public async Task A_spent_id_is_left_out_of_the_next_send(string code, string detail)
    {
        await Reply(HttpStatusCode.Conflict, Problem(code, detail));

        Assert.Contains("(to send it again, leave out --reply-id)", _error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("add --reply-id", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_id_that_holds_another_reply_is_not_advised()
    {
        await Reply(HttpStatusCode.BadRequest, Problem("SND-CLI-003", "reply_conflict: this reply id was used for another reply; nothing was sent"));

        Assert.Contains("reply_conflict", _error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("--reply-id", _error.ToString(), StringComparison.Ordinal);
    }

    // A bare "reply_conflict" is the same id being saved right now; the others say nothing about the id, or the request may have arrived.
    [Theory, Trait("Lane", "unit")]
    [InlineData(HttpStatusCode.BadRequest, "SND-CLI-003", "reply_conflict")]
    [InlineData(HttpStatusCode.BadRequest, "SND-CLI-003", "stale_card")]
    [InlineData(HttpStatusCode.InternalServerError, null, "the answer was lost")]
    public async Task Any_other_failure_keeps_the_id(HttpStatusCode status, string? code, string detail)
    {
        await Reply(status, code is null ? detail : Problem(code, detail));

        Assert.Contains(SameId, _error.ToString(), StringComparison.Ordinal);
    }

    private static string Problem(string code, string detail) => $$"""{"type":"about:blank","title":"{{code}}","status":409,"detail":"{{detail}}"}""";

    private async Task Reply(HttpStatusCode status, string body)
    {
        var row = new BoardCardRow(BoardCardId.From(Card), BoardId.From("brd_1"), "To Do", "Login times out", "AW-12", PrimaryPr: null, HandsOff: false, Version: 2, KnownInstants.Epoch,
            new BoardCardSource(BoardCardSource.Linear, "6f1c2a34-0b5d-4c8e-9a71-2d3e4f5a6b7c", "acme"));
        var read = new GetBoardCardResponse(new AsOf(5, 5, KnownInstants.Epoch, Rebuilding: false, Stalled: false), row, [], []);
        var api = new RoutedApi()
            .OnRaw("/sindri/board-cards/" + Card, HttpStatusCode.OK, Encoding.UTF8.GetString(AwJson.Serialize(read, SliceHarness.Json)))
            .OnPostRaw($"/sindri/boards/cards/{Card}/reply", status, body);
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json, handler: api);

        var code = await new BoardVerbs(client, new Output(_out, _error, SliceHarness.Json)).Run(["card", "reply", Card, "--text", "go on", "--reply-id", Id], TestContext.Current.CancellationToken);

        Assert.NotEqual(0, code);
        _ = Assert.Single(api.Calls, static c => string.Equals(c.Method, "POST", StringComparison.Ordinal));
    }
}
