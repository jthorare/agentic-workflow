using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Jobs;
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

    [Fact(Timeout = 30_000)]
    public async Task Post_act_send_to_board_creates_triage_board_links_url_reuses_board_and_dispatches_to_do_binding()
    {
        var ct = TestContext.Current.CancellationToken;
        var starter = new LinearTriageFakes.RecordingGraphStarter();
        await using var host = await StartHost(ct, starter, includeSecond: true);

        var first = await host.Http.Ask(Post("/sindri/linear/triage/ENG-42/act", $$"""{"action":"send_to_board","clientId":"{{ClientId}}"}""", ItemScenarios.Human(host)));

        Assert.Equal(HttpStatusCode.OK, first.Status);
        Assert.Equal("applied", Text(first.Body, "outcome"));
        Assert.Equal("Added ENG-42 to Triage board (To Do)", Text(first.Body, "message"));

        var triageBoard = await AssertInitialTriageBoard(host, ct);
        await BindToDoWorkflow(host, triageBoard.Id.Value, ct);

        const string SecondClientId = "6e1b507f-4c2d-4d1f-8b68-302e9d0c8f12";
        var second = await host.Http.Ask(Post("/sindri/linear/triage/ENG-43/act", $$"""{"action":"send_to_board","clientId":"{{SecondClientId}}"}""", ItemScenarios.Human(host)));

        Assert.Equal(HttpStatusCode.OK, second.Status);
        Assert.Contains("Added ENG-43 to Triage board (To Do) · started triage-bug-fix@1:", Text(second.Body, "message"), StringComparison.Ordinal);
        Assert.Equal("triage-bug-fix", Assert.Single(starter.Started).Slug.Value);

        await ViewScenarios.CatchUp(host, ct);
        var views = host.App.Services.GetRequiredService<IViewReader>();
        var boardsAfter = await views.List<BoardRow>(ViewNames.Boards, ct);
        Assert.True(boardsAfter.IsSuccess);
        _ = Assert.Single(boardsAfter.Value, static b => !b.Archived && string.Equals(b.Name, "Triage", StringComparison.OrdinalIgnoreCase));
        var cardsAfter = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.Board, triageBoard.Id.Value, ct);
        Assert.True(cardsAfter.IsSuccess);
        Assert.Equal(2, cardsAfter.Value.Count);
    }

    private static async Task<BoardRow> AssertInitialTriageBoard(GoldenHost host, CancellationToken ct)
    {
        await ViewScenarios.CatchUp(host, ct);
        var views = host.App.Services.GetRequiredService<IViewReader>();
        var boards = await views.List<BoardRow>(ViewNames.Boards, ct);
        Assert.True(boards.IsSuccess);
        var triageBoard = Assert.Single(boards.Value, static b => !b.Archived && string.Equals(b.Name, "Triage", StringComparison.OrdinalIgnoreCase));
        Assert.True(triageBoard.AutoMove);
        Assert.Equal(DefaultBoard.Columns, triageBoard.Columns);

        var cards = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.Board, triageBoard.Id.Value, ct);
        Assert.True(cards.IsSuccess);
        var firstCard = Assert.Single(cards.Value);
        Assert.Equal(("To Do", "ENG-42", "Checkout crashes on coupon"), (firstCard.Column, firstCard.IssueKey, firstCard.Title));

        var history = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, firstCard.Id.Value, ct);
        Assert.True(history.IsSuccess);
        Assert.Contains(history.Value, static h => string.Equals(h.Target, "evidence:https://linear.app/acme/issue/ENG-42", StringComparison.Ordinal));
        return triageBoard;
    }

    private static async Task BindToDoWorkflow(GoldenHost host, string boardId, CancellationToken ct)
    {
        var workflows = host.App.Services.GetRequiredService<IWorkflowStore>();
        var wfId = WorkflowId.From("WF-00000000000000000000000000000042");
        var slug = WorkflowSlug.From("triage-bug-fix");
        var spec = new GraphSpec(1, "triage-bug-fix", Description: null, Concurrency: null, Resources: null, [new GraphNode(NodeId.From("start"), "manual", Title: null, [])], []);
        Assert.True((await workflows.Create(wfId, slug, spec, "owner", ct)).IsSuccess);
        Assert.True((await workflows.Activate(wfId, 1, ct)).IsSuccess);

        var saveBinding = await host.Http.Ask(Post(
            $"/sindri/boards/{boardId}/bindings",
            """{"column":"To Do","event":"enter","workflow":"triage-bug-fix"}""",
            ItemScenarios.Human(host)));
        Assert.Equal(HttpStatusCode.OK, saveBinding.Status);
        await ViewScenarios.CatchUp(host, ct);
    }

    private static async Task<GoldenHost> StartHost(CancellationToken ct, IGraphRunStarter? graphStarter = null, bool includeSecond = false)
    {
        var facts = BuildFacts(includeSecond);
        var host = await JobHost.Start(ct, pump: includeSecond, more: services =>
        {
            _ = services.Replace(ServiceDescriptor.Singleton<ILinearIssueFacts>(facts));
            _ = services.Replace(ServiceDescriptor.Singleton<ILinearItemLinks>(new FakeLinearItemLinks()));
            _ = services.Replace(ServiceDescriptor.Singleton<ILinearWriteGate>(new FakeLinearWriteGate().Off(SindriErrors.LinearNoWriteKey.Code)));
            if (graphStarter is not null)
            {
                _ = services.Replace(ServiceDescriptor.Singleton(graphStarter));
            }
        });
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        return host;
    }

    private static FakeLinearIssueFacts BuildFacts(bool includeSecond)
    {
        var viewer = new LinearPersonView("usr-joi", "Joi Example");
        var row = new LinearIssueRowView("ENG-42", "linear:issue/00000000-0000-4000-8000-00000000012a", "https://linear.app/acme/issue/ENG-42", "Checkout crashes on coupon",
            new LinearTeamView("team-eng", "ENG"), new LinearStateView("st-triage", "Triage", "triage"), 1, viewer, Project: null, Cycle: null,
            [new LinearLabelView("lbl-bug", "Bug", "#eb5757")], _at, Link: null, Pr: null);
        var secondRow = new LinearIssueRowView("ENG-43", "linear:issue/00000000-0000-4000-8000-00000000012b", "https://linear.app/acme/issue/ENG-43", "Webhook retries drop idempotency header",
            new LinearTeamView("team-eng", "ENG"), new LinearStateView("st-triage", "Triage", "triage"), 2, Assignee: null, Project: null, Cycle: null,
            [new LinearLabelView("lbl-bug", "Bug", Color: null)], _at.AddMinutes(-5), Link: null, Pr: null);
        LinearIssueRowView[] rows = includeSecond ? [row, secondRow] : [row];
        LinearIssueDetailFacts[] details = includeSecond
            ? [new LinearIssueDetailFacts(row, "Coupon stack trace", Removed: false, []), new LinearIssueDetailFacts(secondRow, "Webhook stack trace", Removed: false, [])]
            : [new LinearIssueDetailFacts(row, "Coupon stack trace", Removed: false, [])];
        return new FakeLinearIssueFacts()
            .WithSource(new LinearSourceFacts(Connected: true, viewer, new LinearFeedView("ok", _at, Code: null, Reread: null)))
            .WithIssues(rows)
            .WithDetails(details);
    }

    private static string Text(string body, string member)
    {
        using var json = JsonDocument.Parse(body);
        return json.RootElement.GetProperty(member).GetString()!;   // why: every asserted field is a non-null string in this route's contract
    }
}
