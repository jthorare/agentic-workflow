using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.LinearTriage;

/// <summary>
/// Real HTTP route tests for <c language="text">/sindri/linear/triage*</c> (#5249):
/// GET session fencing vs plain human read, POST act owner-only 403 SND-AUTH-002 + human 200 + idempotent ClientId replay,
/// and POST on-call owner-only 403 SND-AUTH-002 + human 200 toggle.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class LinearTriageEndpointsTests
{
    private const string ClientId = "5d0a4f6e-3b1c-4c0e-9a57-2f1d8c9b7e01";
    private const string Fence = "<untrusted source=\"sindri:linear\">";
    private static readonly DateTimeOffset _at = new(2026, 12, 18, 2, 0, 0, TimeSpan.Zero);

    [Fact(Timeout = 30_000)]
    public async Task Get_triage_returns_plain_text_to_human_and_fenced_untrusted_text_to_session()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await StartHost(ct);

        var plain = await host.Http.Ask(Get("/sindri/linear/triage", ItemScenarios.Human(host)));
        var fenced = await host.Http.Ask(Get("/sindri/linear/triage", ItemScenarios.Session("demo")));

        Assert.Equal(HttpStatusCode.OK, plain.Status);
        Assert.Equal(HttpStatusCode.OK, fenced.Status);
        using var plainJson = JsonDocument.Parse(plain.Body);
        using var fencedJson = JsonDocument.Parse(fenced.Body);
        var plainTitle = plainJson.RootElement.GetProperty("items")[0].GetProperty("title").GetString();
        var fencedTitle = fencedJson.RootElement.GetProperty("items")[0].GetProperty("title").GetString();
        Assert.Equal("Checkout crashes on coupon", plainTitle);
        Assert.DoesNotContain(Fence, plain.Body, StringComparison.Ordinal);
        Assert.Equal(Fence + "Checkout crashes on coupon</untrusted>", fencedTitle);
        Assert.Equal(Fence + "Joi Example</untrusted>", fencedJson.RootElement.GetProperty("viewer").GetProperty("name").GetString());
    }

    [Fact(Timeout = 30_000)]
    public async Task Post_act_refuses_session_403_SND_AUTH_002_and_replays_human_client_id()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await StartHost(ct);
        var body = $$"""{"action":"accept","clientId":"{{ClientId}}"}""";

        var session = await host.Http.Ask(Post("/sindri/linear/triage/ENG-42/act", body, ItemScenarios.Session("demo")));
        var applied = await host.Http.Ask(Post("/sindri/linear/triage/ENG-42/act", body, ItemScenarios.Human(host)));
        var replayed = await host.Http.Ask(Post("/sindri/linear/triage/ENG-42/act", body, ItemScenarios.Human(host)));
        var after = await host.Http.Ask(Get("/sindri/linear/triage", ItemScenarios.Human(host)));

        Assert.Equal(HttpStatusCode.Forbidden, session.Status);
        Assert.Equal(SindriErrors.AuthRefused.Code, Text(session.Body, "title"));
        Assert.Equal(HttpStatusCode.OK, applied.Status);
        Assert.Equal("applied", Text(applied.Body, "outcome"));
        Assert.Equal(HttpStatusCode.OK, replayed.Status);
        Assert.Equal("replayed", Text(replayed.Body, "outcome"));
        Assert.Equal(HttpStatusCode.OK, after.Status);
        using var afterJson = JsonDocument.Parse(after.Body);
        Assert.Equal(0, afterJson.RootElement.GetProperty("items").GetArrayLength());
    }

    [Fact(Timeout = 30_000)]
    public async Task Post_on_call_refuses_session_403_SND_AUTH_002_and_allows_human_toggle()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await StartHost(ct);

        var session = await host.Http.Ask(Post("/sindri/linear/triage/on-call", """{"enabled":true}""", ItemScenarios.Session("demo")));
        var enabled = await host.Http.Ask(Post("/sindri/linear/triage/on-call", """{"enabled":true}""", ItemScenarios.Human(host)));
        var disabled = await host.Http.Ask(Post("/sindri/linear/triage/on-call", """{"enabled":false}""", ItemScenarios.Human(host)));

        Assert.Equal(HttpStatusCode.Forbidden, session.Status);
        Assert.Equal(SindriErrors.AuthRefused.Code, Text(session.Body, "title"));
        Assert.Equal(HttpStatusCode.OK, enabled.Status);
        Assert.Equal(HttpStatusCode.OK, disabled.Status);
        using var enabledJson = JsonDocument.Parse(enabled.Body);
        using var disabledJson = JsonDocument.Parse(disabled.Body);
        Assert.True(enabledJson.RootElement.GetProperty("onCall").GetProperty("enabled").GetBoolean());
        Assert.True(enabledJson.RootElement.GetProperty("baselined").GetBoolean());
        Assert.False(disabledJson.RootElement.GetProperty("onCall").GetProperty("enabled").GetBoolean());
        Assert.False(disabledJson.RootElement.GetProperty("baselined").GetBoolean());
    }

    private static async Task<GoldenHost> StartHost(CancellationToken ct)
    {
        var viewer = new LinearPersonView("usr-joi", "Joi Example");
        var row = new LinearIssueRowView(
            "ENG-42",
            "linear:issue/00000000-0000-4000-8000-00000000012a",
            "https://linear.app/acme/issue/ENG-42",
            "Checkout crashes on coupon",
            new LinearTeamView("team-eng", "ENG"),
            new LinearStateView("st-triage", "Triage", "triage"),
            1,
            viewer,
            Project: null,
            Cycle: null,
            [new LinearLabelView("lbl-bug", "Bug", "#eb5757")],
            _at,
            Link: null,
            Pr: null);
        var facts = new FakeLinearIssueFacts()
            .WithSource(new LinearSourceFacts(Connected: true, viewer, new LinearFeedView("ok", _at, Code: null, Reread: null)))
            .WithIssues(row)
            .WithDetails(new LinearIssueDetailFacts(row, "Coupon stack trace", Removed: false, []));

        var host = await GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, extra: services =>
        {
            _ = services.Replace(ServiceDescriptor.Singleton<ILinearIssueFacts>(facts));
            _ = services.Replace(ServiceDescriptor.Singleton<ILinearItemLinks>(new FakeLinearItemLinks()));
            _ = services.Replace(ServiceDescriptor.Singleton<ILinearWriteGate>(new FakeLinearWriteGate().Off(SindriErrors.LinearNoWriteKey.Code)));
        });
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        return host;
    }

    private static string Text(string body, string member)
    {
        using var json = JsonDocument.Parse(body);
        return json.RootElement.GetProperty(member).GetString()!;   // why: every asserted field is a non-null string in this route's contract
    }
}
