using System.Net;
using Aw.Sindri.Core.Gateway;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Host;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.ContextCalls;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Gateway;

/// <summary>/sindri/gateway/mcp: off unless the profile says so, 401 without a valid bearer token, and the repo comes from the token, never from the client's headers.</summary>
public sealed class GatewayEndpointTests
{
    private const string Path = "/sindri/gateway/mcp";
    private const string On = GoldenHost.ProfileYaml + "harness:\n  gateway:\n    enabled: true\n";

    private static string Mint(GoldenHost host, string repo = "alpha") =>
        host.App.Services.GetRequiredService<IGatewayTokens>().Mint(RepoName.From(repo), TimeSpan.FromMinutes(5)).Token;

    [Theory(Timeout = 60_000), Trait("Lane", "integration")]
    [InlineData(null)]
    [InlineData("Bearer not-a-real-token")]
    [InlineData("Basic abc")]
    public async Task A_missing_or_unknown_bearer_is_401_SND_GATEWAY_003(string? authorization)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, On);

        var answer = await host.Http.Ask(authorization is null ? Post(Path, "{}") : Post(Path, "{}", ("Authorization", authorization)));

        Assert.Equal((HttpStatusCode.Unauthorized, "SND-GATEWAY-003"), (answer.Status, answer.Code));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task The_gateway_is_off_by_default_even_for_a_live_token()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);

        var answer = await host.Http.Ask(Post(Path, "{}", ("Authorization", "Bearer " + Mint(host))));

        Assert.Equal((HttpStatusCode.ServiceUnavailable, "SND-GATEWAY-001"), (answer.Status, answer.Code));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task An_origin_is_refused_before_the_token_is_read()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, On);

        var answer = await host.Http.Ask(Post(Path, "{}", ("Authorization", "Bearer " + Mint(host)), ("Origin", "http://127.0.0.1:9")));

        Assert.Equal((HttpStatusCode.Forbidden, "SND-API-008"), (answer.Status, answer.Code));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task A_valid_token_connects_and_the_clients_own_caller_and_repo_headers_are_ignored()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, On);

        // A malformed repo header is 400 SND-API-007 on /sindri/mcp, and a human caller without the start token is 403; here both are dropped.
        await using var mcp = await McpSession.Open(host, Path, "bad repo!!", ct, ("Authorization", "Bearer " + Mint(host)), (SindriHeaders.Caller, "human"));

        Assert.NotEmpty(await mcp.Client.ListToolsAsync(cancellationToken: ct));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task The_plain_mcp_route_does_not_take_the_token()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, On);

        var answer = await host.Http.Ask(Post("/sindri/mcp", "{}", ("Authorization", "Bearer " + Mint(host)), (SindriHeaders.Repo, "bad repo!!")));

        Assert.Equal(HttpStatusCode.BadRequest, answer.Status);
    }
}
