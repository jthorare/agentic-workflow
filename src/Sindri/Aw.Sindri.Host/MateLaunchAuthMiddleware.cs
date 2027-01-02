using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Host.Mcp;

namespace Aw.Sindri.Host;

/// <summary>
/// Host.Auth for the Centralized Mate's endpoint (Boards PR 8, R5-08). It runs before <c lang="text">UseMcpCaller</c>, which drops the launch secret header: a request to /sindri/mate/mcp must name the Mate launch
/// in X-Sindri-Launch and carry its secret in X-Sindri-Launch-Secret, and the secret is checked against the stored hash (<see cref="ILaunchSecretVerifier.Verify"/>). Anything else is 403 SND-AUTH-003 and goes no
/// further: no MCP transport, no tool lookup. Another open launch's secret is refused too, because only the Mate launch opens this route.
/// </summary>
internal static partial class MateLaunchAuthMiddleware
{
    private static readonly object _verifiedKey = new();

    internal static WebApplication UseMateLaunchAuth(this WebApplication app)
    {
        _ = app.Use(Invoke);
        return app;
    }

    internal static bool IsVerified(HttpContext context) =>
        context.Items.TryGetValue(_verifiedKey, out var value) && value is true;

    private static async Task Invoke(HttpContext context, RequestDelegate next)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<McpRouteMetadata>() is not { Kind: McpEndpointKind.Mate })
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var headers = context.Request.Headers;
        var services = context.RequestServices;
        var verified = LaunchId.TryParse(headers[SindriHeaders.Launch].ToString(), provider: null, out var launch)
            && headers[SindriHeaders.LaunchSecret].ToString() is { Length: > 0 } secret
            && services.GetRequiredService<IMateLaunch>().IsCurrent(launch)
            && services.GetRequiredService<ILaunchSecretVerifier>().Verify(launch, new LaunchSecret(secret)).IsSuccess;
        if (!verified)
        {
            LogRefused(services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(MateLaunchAuthMiddleware)), context.Request.Method);
            await ApiProblems.Write(context, SindriErrors.AuthLaunchSecret.Code, StatusCodes.Status403Forbidden,
                "The Mate's endpoint opens only for the Mate launch's secret (fix: call through the Mate forwarder; 'sindri mate restart' starts a fresh Mate)").ConfigureAwait(false);
            return;
        }

        context.Items[_verifiedKey] = true;
        await next(context).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "SND-AUTH-003 {Method} /sindri/mate/mcp refused: not the Mate launch's secret")]
    private static partial void LogRefused(ILogger logger, string method);
}
