using System.Net;
using System.Text.Json;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Host;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.ContextCalls;
using Aw.Sindri.Tests.Jobs;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>
/// The Mate's trust boundary (Boards PR 8, GH-MATE-FULL-AUTH): /sindri/mate/mcp opens only for the Mate launch's secret, and the check runs before the MCP caller middleware and before any tool lookup. A caller that
/// does not hold the secret never reaches MCP; the verified Mate gets the full owner tool surface and owner caller authority, while standard /sindri/mcp and non-Mate launches stay restricted.
/// </summary>
public sealed class MateForwarderFenceAndMiddlewareTests(PlainMcpHost plain) : IClassFixture<PlainMcpHost>
{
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
    public async Task The_mate_lists_the_full_owner_tool_surface()
    {
        var mate = Mint();
        var ct = TestContext.Current.CancellationToken;

        await using var mcp = await McpSession.OpenAt(plain.Host, MateSession.McpPath, repo: null, ct, (SindriHeaders.Launch, mate.Launch.Value), (SindriHeaders.LaunchSecret, mate.Secret.Value));
        var listed = (await mcp.Client.ListToolsAsync(cancellationToken: ct)).ToList();

        Assert.NotEmpty(listed);
        Assert.All(listed, t => Assert.True(MateToolPolicy.Allows(t.Name), t.Name + " is not allowed by MateToolPolicy"));
        Assert.Contains(listed, t => t.Name == "board_create");
        Assert.Contains(listed, t => t.Name == "board_card_move");
        Assert.Contains(listed, t => t.Name == "context_query");
        Assert.Contains(listed, t => t.Name == "workflow_run");
        Assert.Contains(listed, t => t.Name == "workflow_rerun");
        Assert.Contains(listed, t => t.Name == "workflow_replace");
        Assert.Contains(listed, t => t.Name == "workflow_delete");
        Assert.Contains(listed, t => t.Name == "worktree_create");
        Assert.Contains(listed, t => t.Name == "pr_wait");
        Assert.Contains(listed, t => t.Name == "agents_start");
        Assert.Contains(listed, t => t.Name == "connection_add");
        Assert.Contains(listed, t => t.Name == "toolkit_create");
        Assert.Contains(listed, t => t.Name == "resources_purge");
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task The_mate_can_call_owner_and_admin_tools_without_SND_AUTH_002()
    {
        var mate = Mint();
        var ct = TestContext.Current.CancellationToken;

        await using var mcp = await McpSession.OpenAt(plain.Host, MateSession.McpPath, repo: null, ct, (SindriHeaders.Launch, mate.Launch.Value), (SindriHeaders.LaunchSecret, mate.Secret.Value));
        foreach (var tool in new[] { "connection_list", "resources_list", "toolkit_list" })
        {
            var result = await mcp.Call(tool, "{}", ct);
            var text = string.Join(' ', result.Content.OfType<TextContentBlock>().Select(c => c.Text));
            Assert.True(result.IsError is not true, $"{tool} failed: {text}");
            Assert.DoesNotContain("SND-AUTH-002", text, StringComparison.Ordinal);
        }
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task The_mate_card_move_records_human_mate_actor_while_a_non_mate_launched_session_stays_restricted()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        var views = host.App.Services.GetRequiredService<IProjectorStatus>();
        await CommandsReady(host, views, ct);

        var created = await host.Http.Ask(Post("/sindri/boards", """{"name":"Mate Owner Board"}""", JobHost.Human(host)));
        Assert.Equal(HttpStatusCode.OK, created.Status);
        var boardId = JsonDocument.Parse(created.Body).RootElement.GetProperty("board").GetProperty("id").GetString()!;
        var createdSeq = JsonDocument.Parse(created.Body).RootElement.GetProperty("accepted").GetProperty("sequence").GetInt64();
        _ = await views.WaitFor(createdSeq, TimeSpan.FromSeconds(5), ct);

        var mate = host.App.Services.GetRequiredService<IMateLaunch>().Mint().Value;
        await using var mateMcp = await McpSession.OpenAt(host, MateSession.McpPath, repo: null, ct, (SindriHeaders.Launch, mate.Launch.Value), (SindriHeaders.LaunchSecret, mate.Secret.Value));
        var added = await mateMcp.Call("board_card_upsert", $$"""{"board":"{{boardId}}","title":"Retrigger card","column":"To Do"}""", ct);
        Assert.True(added.IsError is not true, string.Join(' ', added.Content.OfType<TextContentBlock>().Select(c => c.Text)));
        var cardId = added.StructuredContent!.Value.GetProperty("card").GetProperty("id").GetString()!;
        var move = await mateMcp.Call("board_card_move", $$"""{"card":"{{cardId}}","column":"In Progress"}""", ct);
        Assert.True(move.IsError is not true, string.Join(' ', move.Content.OfType<TextContentBlock>().Select(c => c.Text)));
        var moveSeq = move.StructuredContent!.Value.GetProperty("accepted").GetProperty("sequence").GetInt64();
        _ = await views.WaitFor(moveSeq, TimeSpan.FromSeconds(5), ct);

        var detail = await mateMcp.Call("board_card_get", $$"""{"card":"{{cardId}}"}""", ct);
        Assert.True(detail.IsError is not true);
        var actors = detail.StructuredContent!.Value.GetProperty("history").EnumerateArray().Select(static h => h.GetProperty("actor").GetString()).ToList();
        Assert.Contains("human:mate", actors, StringComparer.Ordinal);

        // Mate passes the owner-only gate on agents_start (never SND-AUTH-002).
        var mateStart = await mateMcp.Call("agents_start", """{"repo":"alpha","agent":"claude-code","actId":"k3j9x0a1"}""", ct);
        Assert.DoesNotContain("SND-AUTH-002", string.Join(' ', mateStart.Content.OfType<TextContentBlock>().Select(c => c.Text)), StringComparison.Ordinal);

        // An ordinary non-Mate Step launch on /sindri/mcp still gets SND-AUTH-002 on owner-only tools such as agents_start.
        var stepLaunch = LaunchId.From("LCH-00000000000000000000000000000b02");
        LaunchSecrets.Write(host.App.Services.GetRequiredService<LauncherOptions>().SecretsDirectory, stepLaunch, "step-secret");
        await using var stepMcp = await McpSession.OpenAt(host, "/sindri/mcp", repo: "alpha", ct, (SindriHeaders.Launch, stepLaunch.Value));
        var refused = await stepMcp.Call("agents_start", """{"repo":"alpha","agent":"claude-code","actId":"k3j9x0a2"}""", ct);
        Assert.Equal(true, refused.IsError);
        Assert.Contains("SND-AUTH-002", string.Join(' ', refused.Content.OfType<TextContentBlock>().Select(c => c.Text)), StringComparison.Ordinal);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task The_mate_can_read_boards_and_pr_radar_without_a_repo_header_while_standard_mcp_still_requires_one()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        var views = host.App.Services.GetRequiredService<IProjectorStatus>();
        await CommandsReady(host, views, ct);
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

    // why: a command that reads views answers 503 while they still rebuild after the start (#5771), and a cursor past 1 does not say the rebuild ended
    private static async Task CommandsReady(GoldenHost host, IProjectorStatus views, CancellationToken ct)
    {
        await using var scope = host.App.Services.CreateAsyncScope();
        var ledger = scope.ServiceProvider.GetRequiredService<ILedgerStore>();
        while ((await ViewsReady.Wait(views, ledger, "the test waits", ct)).IsError)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), TimeProvider.System, ct);
        }
    }
}
