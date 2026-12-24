using Aw.Sindri.Tests.ContextCalls;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>worktree_create's 'base' argument over MCP (#5154): it is in the input schema, it reaches the service (a base that could be a git option is SND-WT-001 there), and a base that is no string or a misspelt name is a schema refusal.</summary>
public sealed class WorktreeCreateToolTests
{
    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Worktree_create_lists_base_in_its_schema_and_refuses_one_that_could_be_an_option_with_SND_WT_001()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);

        var tool = Assert.Single(await mcp.Client.ListToolsAsync(cancellationToken: ct), t => t.Name == "worktree_create");
        var option = await mcp.Call("worktree_create", """{"branch":"feat/x","base":"--detach"}""", ct);
        var range = await mcp.Call("worktree_create", """{"branch":"feat/x","base":"main..feat/y"}""", ct);
        var head = await mcp.Call("worktree_create", """{"branch":"feat/x","base":"HEAD"}""", ct);
        var wrongType = await mcp.Call("worktree_create", """{"branch":"feat/x","base":5}""", ct);
        var misspelt = await mcp.Call("worktree_create", """{"branch":"feat/x","start":"main"}""", ct);

        Assert.Equal("string", tool.JsonSchema.GetProperty("properties").GetProperty("base").GetProperty("type").GetString());
        Assert.DoesNotContain("base", tool.JsonSchema.GetProperty("required").EnumerateArray().Select(static r => r.GetString()), StringComparer.Ordinal);
        Assert.Equal("SND-WT-001", Code(option));
        Assert.Equal("SND-WT-001", Code(range));
        Assert.Equal("SND-WT-001", Code(head));
        var reuseWrongType = await mcp.Call("worktree_create", """{"branch":"feat/x","reuseClean":"yes"}""", ct);

        Assert.Equal("boolean", tool.JsonSchema.GetProperty("properties").GetProperty("reuseClean").GetProperty("type").GetString());
        Assert.DoesNotContain("reuseClean", tool.JsonSchema.GetProperty("required").EnumerateArray().Select(static r => r.GetString()), StringComparer.Ordinal);
        Assert.Equal("SND-CONTEXT-022", Code(reuseWrongType));
        Assert.Equal("SND-CONTEXT-022", Code(wrongType));
        Assert.Equal("SND-CONTEXT-022", Code(misspelt));
    }

    private static string? Code(CallToolResult result) => result.StructuredContent is { } s && s.TryGetProperty("code", out var code) ? code.GetString() : null;
}
