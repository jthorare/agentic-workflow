using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.ContextCalls;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>tools/list under the profile's 'mcp.surface' (Executor MCP layer, PR 2): compact lists the nine core tools and still runs the rest by name; full lists everything.</summary>
public sealed class McpCompactSurfaceTests
{
    private static readonly string[] _core =
        ["sindri_status", "sindri_queue", "sindri_item", "sindri_request", "sindri_handoff", "agent_bind", "worktree_create", "workflow_run", "workflow_call"];

    private const string Compact = GoldenHost.ProfileYaml + "mcp:\n  surface: compact\n";
    private const string Full = GoldenHost.ProfileYaml + "mcp:\n  surface: full\n";

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Compact_lists_exactly_the_nine_core_tools_in_a_fixed_order()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, Compact);
        await using var mcp = await McpSession.Open(host, "alpha", ct);

        var tools = await mcp.Client.ListToolsAsync(cancellationToken: ct);

        Assert.Equal(_core, tools.Select(t => t.Name), StringComparer.Ordinal);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Compact_still_runs_a_tool_it_does_not_list()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, Compact);
        await using var mcp = await McpSession.Open(host, "alpha", ct);

        var result = await mcp.Call("workflow_blocks", "{}", ct);

        Assert.NotEqual(true, result.IsError);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task The_catalog_header_lists_every_tool_even_under_compact()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, Compact);
        await using var mcp = await McpSession.Open(host, "alpha", ct, ("X-Sindri-Catalog", "full"));

        var tools = await mcp.Client.ListToolsAsync(cancellationToken: ct);

        Assert.True(tools.Count > _core.Length);
        Assert.All(_core, name => Assert.Contains(tools, t => t.Name == name));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Full_lists_more_than_the_core_tools()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, Full);
        await using var mcp = await McpSession.Open(host, "alpha", ct);

        var tools = await mcp.Client.ListToolsAsync(cancellationToken: ct);

        Assert.True(tools.Count > _core.Length);
    }
}
