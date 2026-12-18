using System.Net;
using System.Text.Json;
using Aw.Context.Testing.Linear;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Callers;

namespace Aw.Sindri.Tests.LinearWrites;

/// <summary>The three Linear project write routes over HTTP (#4980): the status of each ending and what reaches Context.</summary>
public sealed class LinearProjectWriteRouteTests
{
    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("linear-project-create", "applied", HttpStatusCode.Created, "CreateProject")]
    [InlineData("linear-project-create", "unknown", HttpStatusCode.GatewayTimeout, "CreateProject")]
    [InlineData("linear-project-change", "applied", HttpStatusCode.OK, "LiveProject,ChangeProject")]
    [InlineData("linear-project-change", "already-applied", HttpStatusCode.OK, "LiveProject")]
    [InlineData("linear-project-change", "conflict", HttpStatusCode.Conflict, "LiveProject")]
    [InlineData("linear-project-update", "applied", HttpStatusCode.OK, "PostProjectUpdate")]
    public async Task Each_ending_has_its_status_and_sends_only_what_it_should(string slug, string scenario, HttpStatusCode status, string calls)
    {
        var ct = TestContext.Current.CancellationToken;
        var writes = LinearProjectWriteScenarios.Writes(slug, scenario);
        await using var host = await Start(writes, ct);

        var answer = await host.Http.Ask(LinearProjectWriteScenarios.Request(slug, scenario, ItemScenarios.Human(host)));

        Assert.Equal((status, calls), (answer.Status, string.Join(',', writes.Calls.Select(static c => c.Method))));
    }

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("linear-project-create")]
    [InlineData("linear-project-change")]
    [InlineData("linear-project-update")]
    public async Task A_session_gets_403_and_nothing_reaches_Context(string slug)
    {
        var ct = TestContext.Current.CancellationToken;
        var writes = LinearProjectWriteScenarios.Writes(slug, "applied");
        await using var host = await Start(writes, ct);

        var answer = await host.Http.Ask(LinearProjectWriteScenarios.Request(slug, "applied", ItemScenarios.Session("demo")));

        Assert.Equal(HttpStatusCode.Forbidden, answer.Status);
        Assert.Contains("SND-AUTH-002", answer.Body, StringComparison.Ordinal);
        Assert.Empty(writes.Calls);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_conflict_names_the_field_both_values_and_Linears_project()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(LinearProjectWriteScenarios.Writes("linear-project-change", "conflict"), ct);

        var answer = await host.Http.Ask(LinearProjectWriteScenarios.Request("linear-project-change", "conflict", ItemScenarios.Human(host)));

        using var json = JsonDocument.Parse(answer.Body);
        var root = json.RootElement;
        Assert.Equal("SND-LINEAR-409", root.GetProperty("title").GetString());
        var field = Assert.Single(root.GetProperty("fields").EnumerateArray());
        Assert.Equal(("name", "Sync", "Sync worker"), (field.GetProperty("field").GetString(), field.GetProperty("opened").GetString(), field.GetProperty("linear").GetString()));
        Assert.Equal("linear:project/" + LinearProjectWriteScenarios.ProjectId, root.GetProperty("project").GetProperty("project").GetString());
    }

    private static async Task<GoldenHost> Start(FakeContextLinearProjectWrites writes, CancellationToken ct)
    {
        var host = await GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, extra: services => LinearProjectWriteScenarios.Wire(services, writes));
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        return host;
    }
}
