using Aw.Sindri.Contracts.Routes;
using System.Net.Http.Headers;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Gateway;
using Aw.Sindri.Core.Profile;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>
/// The gateway MCP endpoint, /sindri/gateway/mcp: the same tools as /sindri/mcp, for an agent harness that carries a bearer token instead of the repo header. Off unless the profile sets
/// harness.gateway.enabled (SND-GATEWAY-001, 503). A request needs 'Authorization: Bearer &lt;token&gt;' from POST /sindri/gateway/tokens: a missing, unknown or expired token is 401 SND-GATEWAY-003.
/// The repo comes from the token, never from the client: every X-Sindri-* header and the Authorization header are dropped, then X-Sindri-Repo is set from the token and 'X-Sindri-Client: mcp'.
/// So a gateway caller is always an agent session (no human token, launch, instance or run), scoped to the one repo the token was minted for. Any Origin is refused (403, SND-API-008), as on /sindri/mcp.
/// </summary>
internal static partial class GatewayEndpoint
{
    /// <summary>The endpoint's path.</summary>
    internal const string Path = "/sindri/gateway/mcp";

    /// <summary>Before the caller middleware (see <see cref="McpEndpoint.UseMcpCaller"/>).</summary>
    /// <param name="app">The app.</param>
    /// <returns>The app.</returns>
    internal static WebApplication UseGatewayCaller(this WebApplication app)
    {
        _ = app.Use(async (context, next) =>
        {
            if (context.GetEndpoint()?.Metadata.GetMetadata<GatewayRouteMetadata>() is null)
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            if (await Refusal(context).ConfigureAwait(false))
            {
                return;
            }

            var repo = context.RequestServices.GetRequiredService<IGatewayTokens>().Resolve(Bearer(context.Request.Headers.Authorization.ToString()));
            if (repo is not { } scoped)
            {
                LogUnauthorized(context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(GatewayEndpoint)), context.Request.Method);
                context.Response.Headers.WWWAuthenticate = "Bearer";
                await ApiProblems.Write(context, SindriErrors.GatewayUnauthorized.Code, StatusCodes.Status401Unauthorized,
                    "send 'Authorization: Bearer <token>' from POST /sindri/gateway/tokens (fix: sindri gateway token)").ConfigureAwait(false);
                return;
            }

            var headers = context.Request.Headers;
            foreach (var name in headers.Keys.Where(static n => n.StartsWith("X-Sindri-", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                _ = headers.Remove(name);
            }

            _ = headers.Remove("Authorization");
            headers[SindriHeaders.Repo] = scoped.Value;
            headers[SindriHeaders.Client] = "mcp";
            await next(context).ConfigureAwait(false);
        });
        return app;
    }

    // An Origin is refused first (a browser page must not reach a token endpoint), then the profile must have the gateway on.
    private static async Task<bool> Refusal(HttpContext context)
    {
        if (context.Request.Headers.ContainsKey("Origin"))
        {
            await ApiProblems.Write(context, SindriErrors.OriginRefused.Code, StatusCodes.Status403Forbidden,
                $"{context.Request.Path} refuses an Origin header: MCP clients send none").ConfigureAwait(false);
            return true;
        }

        var approved = await context.RequestServices.GetRequiredService<IApprovedProfile>().Latest(context.RequestAborted).ConfigureAwait(false);
        if (approved.IsSuccess && approved.Value is { } loaded && HarnessProfileSettings.GatewayEnabled(loaded.Profile.Harness))
        {
            return false;
        }

        await ApiProblems.Write(context, SindriErrors.GatewayOff.Code, StatusCodes.Status503ServiceUnavailable,
            "the gateway is off (fix: set harness.gateway.enabled: true in the profile)").ConfigureAwait(false);
        return true;
    }

    private static string? Bearer(string authorization) =>
        AuthenticationHeaderValue.TryParse(authorization, out var parsed) && string.Equals(parsed.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) ? parsed.Parameter : null;

    /// <summary>
    /// A gateway token is scoped to one repo, but several tools take 'repo' as an argument: on the gateway route an explicit repo must be the token's (SND-GATEWAY-004), as a bare name or 'owner/name'.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="arguments">The tool call's arguments.</param>
    /// <returns>The refusal, or null off the gateway route or when the repo matches.</returns>
    internal static CallToolResult? RepoMismatch(IServiceProvider services, IDictionary<string, System.Text.Json.JsonElement>? arguments)
    {
        if (!OnGatewayRoute(services) || NamedRepo(arguments) is not { } named)
        {
            return null;
        }

        var scoped = services.GetRequiredService<ICallerContextAccessor>().Current?.Repo?.Value ?? "";
        return Names(named, scoped)
            ? null
            : McpResults.Failure(services, SindriErrors.GatewayRepoMismatch.With(
                $"this gateway token is scoped to '{scoped}', the call names '{named}' (fix: drop the repo argument, or mint a token from that repo's checkout)"));
    }

    private static bool OnGatewayRoute(IServiceProvider services) =>
        services.GetService<IHttpContextAccessor>()?.HttpContext?.GetEndpoint()?.Metadata.GetMetadata<GatewayRouteMetadata>() is not null;

    private static string? NamedRepo(IDictionary<string, System.Text.Json.JsonElement>? arguments) =>
        arguments is not null && arguments.TryGetValue("repo", out var element) && element.ValueKind == System.Text.Json.JsonValueKind.String ? element.GetString() : null;

    private static bool Names(string named, string scoped) =>
        string.Equals(named, scoped, StringComparison.OrdinalIgnoreCase) || named.EndsWith("/" + scoped, StringComparison.OrdinalIgnoreCase);

    /// <summary>Maps the endpoint on the already registered MCP server.</summary>
    /// <param name="app">The app.</param>
    /// <returns>The app.</returns>
    internal static WebApplication MapGatewayMcp(this WebApplication app)
    {
        _ = app.MapMcp(Path).WithMetadata(GatewayRouteMetadata.Instance);
        return app;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "SND-GATEWAY-003 {Method} /sindri/gateway/mcp refused: no valid bearer token")]
    private static partial void LogUnauthorized(ILogger logger, string method);
}
