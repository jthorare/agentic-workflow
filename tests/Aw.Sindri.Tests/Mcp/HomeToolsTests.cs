using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel.Json;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Features.MarkHomeRowDone;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Mcp;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.HomeRoutes;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>home_row_done and home_row_undo (#3031): the same MarkHomeRowDone service as the routes, so a session gets SND-AUTH-002 and a stale version SND-HOME-003; the tools are listed with their schemas.</summary>
[Lane(TestLane.Unit)]
public sealed class HomeToolsTests
{
    private const string Pr = "gh:review:jthorare/agentic-workflow#3120";

    private readonly SliceHarness _h = new();
    private readonly InMemoryHomeView _view = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonNode Structured(CallToolResult result) => JsonNode.Parse(result.StructuredContent!.Value.GetRawText())!;   // why: every tool result carries structuredContent

    private static Dictionary<string, JsonElement> Arguments(params (string Name, object Value)[] pairs) =>
        pairs.ToDictionary(static p => p.Name, static p => JsonSerializer.SerializeToElement(p.Value), StringComparer.Ordinal);

    private ServiceProvider Services() => new ServiceCollection()
        .AddSingleton(AwJson.CreateOptions(SindriJsonContext.Default))
        .AddSingleton(_h.Callers)
        .AddSingleton<IService<MarkHomeRowDoneRequest, MarkHomeRowDoneResponse>>(new MarkHomeRowDoneService(_view, new HomeOwnerWriter(_h.Store, _h.Events, _h.Held), _h.Callers, _h.Clock))
        .BuildServiceProvider();

    [Fact]
    public void tools_list_names_both_tools_with_an_object_schema_that_requires_id_and_version()
    {
        Assert.Equal(["home_row_done", "home_row_undo"], HomeTools.All.Select(static t => t.Name), StringComparer.Ordinal);
        Assert.All(HomeTools.All, static t =>
        {
            Assert.Equal("object", t.InputSchema.GetProperty("type").GetString());
            Assert.Equal(["id", "version"], t.InputSchema.GetProperty("required").EnumerateArray().Select(static e => e.GetString()), StringComparer.Ordinal);
            Assert.True(t.InputSchema.GetProperty("properties").TryGetProperty("headSha", out _) == (t.Name == "home_row_done"));
            Assert.False(t.Annotations!.ReadOnlyHint);
        });
    }

    [Fact]
    public async Task a_session_that_marks_a_row_done_is_refused_with_SND_AUTH_002()
    {
        _view.Put(HomeFixture.Row(Pr, position: 1));
        await using var services = Services();
        using var session = _h.Callers.Enter(A.Caller().Session().Build());

        var result = await HomeTools.Call(HomeTools.Done, services, Arguments(("id", Pr), ("version", 1)), Token);

        Assert.True(result.IsError);
        Assert.Equal("SND-AUTH-002", Structured(result)["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task a_stale_version_is_SND_HOME_003_for_done_and_for_undo()
    {
        _view.Put(HomeFixture.Row(Pr, position: 1) with { Version = 3 });
        await using var services = Services();
        using var human = _h.Callers.Enter(A.Caller().Human().Build());

        var done = await HomeTools.Call(HomeTools.Done, services, Arguments(("id", Pr), ("version", 2)), Token);
        var undo = await HomeTools.Call(HomeTools.Undo, services, Arguments(("id", Pr), ("version", 2)), Token);

        Assert.Equal(["SND-HOME-003", "SND-HOME-003"], [Structured(done)["code"]!.GetValue<string>(), Structured(undo)["code"]!.GetValue<string>()]);
    }

    [Fact]
    public async Task the_owner_marks_a_row_done_and_the_answer_is_the_row_with_its_title_fenced()
    {
        _view.Put(HomeFixture.Row(Pr, position: 1) with { Version = 3 });
        _ = await _h.HoldLease();
        await using var services = Services();
        using var human = _h.Callers.Enter(A.Caller().Human().Build());

        var result = await HomeTools.Call(HomeTools.Done, services, Arguments(("id", Pr), ("version", 3), ("headSha", "abc1234")), Token);

        Assert.True(result.IsError != true);
        var row = Structured(result)["row"]!;
        Assert.Equal(4, row["version"]!.GetValue<int>());
        Assert.Equal("done", row["state"]!.GetValue<string>(), ignoreCase: true);
        Assert.Equal("untrusted", row["trust"]!.GetValue<string>());   // fenced like other tools' free text
        Assert.StartsWith("<untrusted", row["title"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task a_call_without_a_version_is_SND_HOME_011()
    {
        _view.Put(HomeFixture.Row(Pr, position: 1));
        await using var services = Services();
        using var human = _h.Callers.Enter(A.Caller().Human().Build());

        var result = await HomeTools.Call(HomeTools.Done, services, Arguments(("id", Pr)), Token);

        Assert.Equal("SND-HOME-011", Structured(result)["code"]!.GetValue<string>());
    }
}
