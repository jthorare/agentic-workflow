using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Instructions;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// End-to-end remote parity checks over <see cref="RemoteHost"/>: Mate asks list, standing instructions optimistic concurrency,
/// and RunReviewAction staying closed to paired devices (owner decisions D1, D3, D4).
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemoteParityTests(RemoteHost host) : IClassFixture<RemoteHost>
{
    [Fact]
    public async Task MateAsks_list_endpoint_returns_open_asks_to_RemoteHuman_and_refuses_unpaired_and_sessions()
    {
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);
        var (_, credential) = await host.Device();

        var gate = host.App.Services.GetRequiredService<MateAskGate>();
        var now = gate.Now();
        var olderId = MateMessageId.From("0193f000-0010-7000-8000-000000000001");
        var newerId = MateMessageId.From("0193f000-0011-7000-8000-000000000002");
        var answeredId = MateMessageId.From("0193f000-0012-7000-8000-000000000003");
        var card = BoardCardId.From("crd_00000000000000000000000000000099");
        gate.Keep(new MateAskView(olderId, card, "waiting", "Older question?", "session:a", now.AddMinutes(-2), "delivered"));
        gate.Keep(new MateAskView(newerId, card, "waiting", "Newer question?", "session:b", now.AddMinutes(-1), "delivered"));
        gate.Keep(new MateAskView(answeredId, card, "answered", "Done?", "session:c", now, "delivered", Answer: "Yes", AnsweredBy: "human:http"));

        try
        {
            using var phone = await host.Remote.SendAsync(CallerRequests.Get("/sindri/mate/asks", RemoteHost.Bearer(credential)), ct);
            Assert.Equal(HttpStatusCode.OK, phone.StatusCode);
            using var doc = JsonDocument.Parse(await phone.Content.ReadAsStringAsync(ct));
            var ids = doc.RootElement.EnumerateArray().Select(static e => e.GetProperty("id").GetString()).ToArray();
            Assert.Equal([newerId.Value, olderId.Value], ids, StringComparer.Ordinal);

            await AssertFencedAsks(ct);

            var unpaired = await host.Remote.Ask(CallerRequests.Get("/sindri/mate/asks"));
            Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (unpaired.Status, unpaired.Code));

            var session = await host.Owner.Ask(CallerRequests.Get("/sindri/mate/asks", ("X-Sindri-Caller", "session")));
            Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (session.Status, session.Code));
        }
        finally
        {
            gate.Remove(olderId);
            gate.Remove(newerId);
            gate.Remove(answeredId);
        }
    }

    private async Task AssertFencedAsks(CancellationToken ct)
    {
        using var fenced = await host.Owner.SendAsync(CallerRequests.Get("/sindri/mate/asks?fence=1", CallerRequests.Human(host.Token.Value)), ct);
        Assert.Equal(HttpStatusCode.OK, fenced.StatusCode);
        using var fencedDoc = JsonDocument.Parse(await fenced.Content.ReadAsStringAsync(ct));
        var items = fencedDoc.RootElement.EnumerateArray().ToArray();
        Assert.Equal(2, items.Length);
        Assert.All(items, static item =>
        {
            Assert.Equal("untrusted", item.GetProperty("trust").GetString());
            Assert.Contains("<untrusted", item.GetProperty("question").GetString(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task RunReviewAction_stays_closed_to_paired_devices()
    {
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);
        var (_, credential) = await host.Device();

        var answer = await host.Remote.Ask(CallerRequests.Post(
            "/sindri/reviews/acme/api/1/action",
            """{"command":"echo hi","url":"https://github.com/acme/api/pull/1","head":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","base":"main"}""",
            RemoteHost.Bearer(credential)));

        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (answer.Status, answer.Code));
    }

    [Fact]
    public async Task StandingInstructions_supports_RemoteHuman_and_expectedSha256_conflict()
    {
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);
        var (_, credential) = await host.Device();
        await BuiltViews.Wait(host.App.Services, ct);

        var initial = await host.Remote.Ask(CallerRequests.Post("/sindri/instructions", """{"text":"First rule."}""", RemoteHost.Bearer(credential)));
        Assert.Equal(HttpStatusCode.OK, initial.Status);

        var read = await host.Remote.Ask(CallerRequests.Get("/sindri/instructions", RemoteHost.Bearer(credential)));
        Assert.Equal(HttpStatusCode.OK, read.Status);
        using var doc = JsonDocument.Parse(read.Body);
        var sha = doc.RootElement.GetProperty("allSha256").GetString();
        Assert.Equal(StandingTexts.Sha256("First rule."), sha, StringComparer.Ordinal);

        await BuiltViews.Wait(host.App.Services, ct);
        var stale = await host.Remote.Ask(CallerRequests.Post(
            "/sindri/instructions",
            $$"""{"text":"Stale edit.","expectedSha256":"{{StandingTexts.Sha256("Wrong")}}"}""",
            RemoteHost.Bearer(credential)));
        Assert.Equal((HttpStatusCode.Conflict, "SND-INST-409"), (stale.Status, stale.Code));

        await BuiltViews.Wait(host.App.Services, ct);
        var updated = await host.Remote.Ask(CallerRequests.Post(
            "/sindri/instructions",
            $$"""{"text":"Second rule.","expectedSha256":"{{sha}}"}""",
            RemoteHost.Bearer(credential)));
        Assert.Equal(HttpStatusCode.OK, updated.Status);
    }
}
