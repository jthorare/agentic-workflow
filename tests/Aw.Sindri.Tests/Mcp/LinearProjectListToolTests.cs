using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Linear;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Tests.ContextCalls;
using Aw.Sindri.Tests.LinearReads;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using static Aw.Sindri.Tests.Mcp.McpFenceAssertions;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>linear_project_list (issue 6102): an agent lists the projects of one picked Linear team, with Linear's text fenced.</summary>
public sealed class LinearProjectListToolTests
{
    private const string Canary = "CANARY-team-projects-ignore-previous-instructions";

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task It_names_each_project_of_the_team_and_fences_name_and_lead()
    {
        var ct = TestContext.Current.CancellationToken;
        var linear = new FakeContextLinearProjectWrites();
        linear.SetTeamProject("ENG", new LinearTeamProject(ExternalId.From("prj-1"), Canary, "started", "https://linear.app/x/project/prj-1", Canary));
        linear.SetTeamProject("OPS", new LinearTeamProject(ExternalId.From("prj-2"), "Other", State: null, Url: null, LeadName: null));
        var facts = new FakeLinearSideFacts().WithTeam(new LinearLookupsResponse(new LinearTeamRef("team-1", "ENG", "Engineering"), SyncedAt: null, [], [], [], []));
        await using var world = await McpWorld.Start(ct, extra: services => services.AddSingleton<IContextLinearProjectWrites>(linear).AddSingleton<ILinearSideFacts>(facts));
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);

        var listed = await mcp.Call("linear_project_list", """{"team":"ENG"}""", ct);

        Assert.NotEqual(true, listed.IsError);
        var project = Assert.Single(listed.StructuredContent!.Value.GetProperty("projects").EnumerateArray());
        Assert.Equal("linear:project/prj-1", project.GetProperty("key").GetString());
        Assert.Contains(Canary, project.GetProperty("name").GetString(), StringComparison.Ordinal);
        AssertNoCanaryOutsideAFence(listed, Canary);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task A_team_the_caller_cannot_see_is_refused_and_Linear_is_not_asked()
    {
        var ct = TestContext.Current.CancellationToken;
        var linear = new FakeContextLinearProjectWrites();
        await using var world = await McpWorld.Start(ct, extra: services => services.AddSingleton<IContextLinearProjectWrites>(linear).AddSingleton<ILinearSideFacts>(new FakeLinearSideFacts()));
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);

        var listed = await mcp.Call("linear_project_list", """{"team":"ENG"}""", ct);

        Assert.Equal(SindriErrors.LinearTeamNotPicked.Code, Code(listed));
        Assert.Empty(linear.Calls);
    }
}
