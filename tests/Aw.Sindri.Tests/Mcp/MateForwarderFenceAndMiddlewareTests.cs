using System.Net;
using System.Text.Json;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Host;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.ContextCalls;
using Aw.Sindri.Tests.Jobs;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>
/// The Mate's trust boundary (Boards PR 8): /sindri/mate/mcp opens only for the Mate launch's secret, and the check runs before the MCP caller middleware and before any tool lookup. A caller that
/// does not hold the secret never reaches MCP, and the Mate that does can list and call reads only.
/// </summary>
public sealed class MateForwarderFenceAndMiddlewareTests(PlainMcpHost plain) : IClassFixture<PlainMcpHost>
{
    private static readonly string[] _disallowedTools = ["connection_add", "connection_remove", "resources_purge", "workflow_delete", "toolkit_create", "toolkit__nothing__run"];

    private MateCredentials Mint() => plain.Host.App.Services.GetRequiredService<IMateLaunch>().Mint().Value;

    [Fact, Trait("Lane", "integration")]
    public async Task A_call_with_no_launch_headers_is_403_SND_AUTH_003_and_never_reaches_mcp()
    {
        _ = Mint();

        var answer = await plain.Host.Http.Ask(Post(MateSession.McpPath, "{}"));

        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-003"), (answer.Status, answer.Code));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_wrong_secret_is_403_SND_AUTH_003()
    {
        var mate = Mint();

        var answer = await plain.Host.Http.Ask(Post(MateSession.McpPath, "{}", (SindriHeaders.Launch, mate.Launch.Value), (SindriHeaders.LaunchSecret, "not-the-secret")));

        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-003"), (answer.Status, answer.Code));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Another_open_launchs_secret_does_not_open_the_mate_route()
    {
        _ = Mint();
        var other = LaunchId.From("LCH-00000000000000000000000000000a01");
        LaunchSecrets.Write(plain.Host.App.Services.GetRequiredService<LauncherOptions>().SecretsDirectory, other, "other-secret");

        var answer = await plain.Host.Http.Ask(Post(MateSession.McpPath, "{}", (SindriHeaders.Launch, other.Value), (SindriHeaders.LaunchSecret, "other-secret")));

        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-003"), (answer.Status, answer.Code));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Host_auth_runs_before_the_mcp_caller_middleware_which_drops_the_secret_header()
    {
        var mate = Mint();

        // UseMcpCaller removes X-Sindri-Launch-Secret: the right secret passes only because the check runs first, and the transport then answers the empty body (not an auth refusal)
        var answer = await plain.Host.Http.Ask(Post(MateSession.McpPath, "{}", (SindriHeaders.Launch, mate.Launch.Value), (SindriHeaders.LaunchSecret, mate.Secret.Value)));

        Assert.NotEqual(HttpStatusCode.Forbidden, answer.Status);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_ordinary_route_ignores_the_mate_secret_and_keeps_its_full_tool_list()
    {
        var mate = Mint();
        var ct = TestContext.Current.CancellationToken;

        await using var mcp = await McpSession.Open(plain.Host, "alpha", ct, (SindriHeaders.Launch, mate.Launch.Value), (SindriHeaders.LaunchSecret, mate.Secret.Value));

        // the ordinary route strips the secret and lists every tool: only the Mate's own route narrows to reads
        var tools = await mcp.Client.ListToolsAsync(cancellationToken: ct);
        Assert.Contains(tools, t => t.Name == "board_create");
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task The_mate_lists_its_dedicated_orchestrator_tools()
    {
        var mate = Mint();
        var ct = TestContext.Current.CancellationToken;

        await using var mcp = await McpSession.OpenAt(plain.Host, MateSession.McpPath, repo: null, ct, (SindriHeaders.Launch, mate.Launch.Value), (SindriHeaders.LaunchSecret, mate.Secret.Value));
        var listed = (await mcp.Client.ListToolsAsync(cancellationToken: ct)).ToList();

        Assert.NotEmpty(listed);
        Assert.All(listed, t => Assert.True(MateToolPolicy.Allows(t.Name), t.Name + " is not on the Mate list"));
        Assert.Contains(listed, t => t.Name == "board_create");
        Assert.Contains(listed, t => t.Name == "board_card_move");
        Assert.Contains(listed, t => t.Name == "context_query");
        Assert.Contains(listed, t => t.Name == "workflow_run");
        Assert.Contains(listed, t => t.Name == "workflow_replace");
        Assert.Contains(listed, t => t.Name == "worktree_create");
        Assert.Contains(listed, t => t.Name == "pr_wait");
        Assert.Contains(listed, t => t.Name == "agents_start");
        Assert.DoesNotContain(listed, t => t.Name == "connection_add");
        Assert.DoesNotContain(listed, t => t.Name == "toolkit_create");
        Assert.DoesNotContain(listed, t => t.Name == "resources_purge");
        Assert.Equal(MateToolPolicy.Allowed.Order(StringComparer.Ordinal), listed.Select(static t => t.Name).Order(StringComparer.Ordinal), StringComparer.Ordinal);   // every name on the list is a real tool
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task The_mate_cannot_call_disallowed_admin_or_toolkit_tools_and_nothing_is_dispatched()
    {
        var mate = Mint();
        var ct = TestContext.Current.CancellationToken;

        await using var mcp = await McpSession.OpenAt(plain.Host, MateSession.McpPath, repo: null, ct, (SindriHeaders.Launch, mate.Launch.Value), (SindriHeaders.LaunchSecret, mate.Secret.Value));
        var refused = new List<CallToolResult>();
        foreach (var tool in _disallowedTools)
        {
            refused.Add(await mcp.Call(tool, "{}", ct));
        }

        Assert.All(refused, r => Assert.True(r.IsError));
        Assert.All(refused, r => Assert.Contains("SND-AUTH-002", string.Join(' ', r.Content.OfType<TextContentBlock>().Select(c => c.Text)), StringComparison.Ordinal));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task The_mate_can_read_boards_and_pr_radar_without_a_repo_header_while_standard_mcp_still_requires_one()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        var views = host.App.Services.GetRequiredService<IProjectorStatus>();
        _ = await views.WaitFor(1, TimeSpan.FromSeconds(5), ct);
        var created = await host.Http.Ask(Post("/sindri/boards", """{"name":"Mate Board"}""", JobHost.Human(host)));
        Assert.Equal(HttpStatusCode.OK, created.Status);
        var root = JsonDocument.Parse(created.Body).RootElement;
        var boardId = root.GetProperty("board").GetProperty("id").GetString();
        var seq = root.GetProperty("accepted").GetProperty("sequence").GetInt64();
        _ = await views.WaitFor(seq, TimeSpan.FromSeconds(5), ct);

        var mate = host.App.Services.GetRequiredService<IMateLaunch>().Mint().Value;
        await using var mateMcp = await McpSession.OpenAt(host, MateSession.McpPath, repo: null, ct, (SindriHeaders.Launch, mate.Launch.Value), (SindriHeaders.LaunchSecret, mate.Secret.Value));
        var board = await mateMcp.Call("board_get", $$"""{"board":"{{boardId}}"}""", ct);
        Assert.True(board.IsError is not true, string.Join(' ', board.Content.OfType<TextContentBlock>().Select(c => c.Text)));
        var radar = await mateMcp.Call("board_pr_radar", "{}", ct);
        Assert.True(radar.IsError is not true, string.Join(' ', radar.Content.OfType<TextContentBlock>().Select(c => c.Text)));

        // A standard /sindri/mcp session without X-Sindri-Repo must still be refused SND-CONTEXT-021 even if it replays the Mate's X-Sindri-Launch header.
        await using var standardMcp = await McpSession.OpenAt(host, "/sindri/mcp", repo: null, ct, (SindriHeaders.Launch, mate.Launch.Value));
        var refused = await standardMcp.Call("board_get", $$"""{"board":"{{boardId}}"}""", ct);
        Assert.Equal(true, refused.IsError);
        Assert.Contains("SND-CONTEXT-021", string.Join(' ', refused.Content.OfType<TextContentBlock>().Select(c => c.Text)), StringComparison.Ordinal);
    }
}
