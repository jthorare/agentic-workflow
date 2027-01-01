using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Jobs;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A column's guidance and workflows over the real host: a person writes them, an agent reads them with its card (issue 6858).</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
[Lane(TestLane.Integration)]
public sealed class ColumnBriefHttpTests
{
    [Fact(Timeout = 60_000)]
    public async Task A_person_writes_the_guidance_and_an_agent_reads_it_with_the_card()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        var human = JobHost.Human(host);
        var agent = ItemScenarios.Session("agent");
        await BuiltViews.Wait(host.App.Services, ct);
        await Seed(host.App.Services.GetRequiredService<IWorkflowStore>(), ct);
        var board = Id((await host.Http.Ask(Post("/sindri/boards", """{"name":"Briefs"}""", human))).Body, "board");
        await ViewScenarios.CatchUp(host, ct);
        var card = Id((await host.Http.Ask(Post("/sindri/board-cards", $$"""{"board":"{{board}}","title":"Fix the login","column":"In Progress"}""", human))).Body, "card");

        const string Rule = """{"column":"In Progress","event":"enter","guidance":"Keep it <small>.","workflows":["bug-to-pr"]}""";
        var refused = await host.Http.Ask(Post($"/sindri/boards/{board}/bindings", Rule, agent));
        var saved = await host.Http.Ask(Post($"/sindri/boards/{board}/bindings", Rule, human));
        await ViewScenarios.CatchUp(host, ct);
        var read = await host.Http.Ask(Get($"/sindri/board-cards/{card}", agent));

        Assert.Equal(SindriErrors.AuthRefused.Code, refused.Code);
        Assert.True(saved.Status == HttpStatusCode.OK, saved.Body);
        Assert.True(read.Status == HttpStatusCode.OK, read.Body);
        using var document = JsonDocument.Parse(read.Body);
        Assert.Equal("Keep it <small>.", document.RootElement.GetProperty("guidance").GetString());
        var flow = Assert.Single(document.RootElement.GetProperty("workflows").EnumerateArray());
        Assert.Equal("bug-to-pr", flow.GetProperty("slug").GetString());
        Assert.Equal("""<untrusted source="sindri:board">Fixes one bug</untrusted>""", flow.GetProperty("purpose").GetString());
        var input = Assert.Single(flow.GetProperty("inputs").EnumerateArray());
        Assert.Contains(">issue<", input.GetProperty("name").GetString(), StringComparison.Ordinal);
        Assert.True(input.GetProperty("required").GetBoolean());
    }

    private static string Id(string body, string field)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.TryGetProperty(field, out var made) ? made.GetProperty("id").GetString()! : throw new InvalidOperationException(body);
    }

    private static async Task Seed(IWorkflowStore workflows, CancellationToken ct)
    {
        var id = WorkflowId.From("WF-00000000000000000000000000006858");
        var spec = new GraphSpec(Version: 1, Name: "Bug to PR", Description: "Fixes one bug", Concurrency: null, Resources: null,
            Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, new JsonObject { [WorkflowInputs.Field] = new JsonObject { ["issue"] = "string" } })], Edges: []);
        _ = (await workflows.Create(id, WorkflowSlug.From("bug-to-pr"), spec, "owner", ct)).Value;
        _ = (await workflows.Activate(id, 1, ct)).Value;
    }
}
