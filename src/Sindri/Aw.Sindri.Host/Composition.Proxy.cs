using System.Globalization;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Host.Listeners;
using Aw.Sindri.Host.Proxy;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Launch.Usage;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Infrastructure.Secrets;
using Aw.Sindri.Infrastructure.Telemetry;

namespace Aw.Sindri.Host;

internal static partial class Composition
{
    /// <summary>Registers the proxy when a connection pointer is set.</summary>
    /// <returns>Null, or why the settings can't be used: serve prints it and stops.</returns>
    internal static string? RegisterProxy(IServiceCollection services, Func<string, string?> environment)
    {
        var anthropic = environment("AW_SINDRI_PROXY_ANTHROPIC");
        var openai = environment("AW_SINDRI_PROXY_OPENAI");
        if (anthropic is null && openai is null)
        {
            return null;
        }

        if (!decimal.TryParse(environment("AW_SINDRI_PROXY_DAILY_USD"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var cap) || cap <= 0 || cap > 1_000_000m)
        {
            return "SND-QUOTA-002 Set AW_SINDRI_PROXY_DAILY_USD to a positive daily budget.";
        }

        var pointers = new Dictionary<string, SecretPointer>(StringComparer.Ordinal);
        if (!Add(pointers, "anthropic", anthropic) || !Add(pointers, "openai", openai))
        {
            return "SND-QUOTA-002 Invalid proxy connection pointer (fix: set AW_SINDRI_PROXY_ANTHROPIC or AW_SINDRI_PROXY_OPENAI to a Sindri connection secret pointer).";
        }

        _ = services.AddSingleton(sp => new TelemetryDatabase(Path.Combine(sp.GetRequiredService<LauncherOptions>().Home, TelemetryDatabase.FileName), cap))
            .AddSingleton<IExtraUsageStore>(static sp => sp.GetRequiredService<TelemetryDatabase>())
            .AddSingleton(static sp => new AlertingQuotaStore(sp.GetRequiredService<TelemetryDatabase>(), sp.GetRequiredService<IServiceScopeFactory>(),
                sp.GetRequiredService<ILogger<AlertingQuotaStore>>()))
            .AddSingleton(static sp => new HttpMessageInvoker(new TokenRefusalHandler(sp.GetRequiredService<ISecretPointers>(), new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
                UseCookies = false,
                ConnectTimeout = TimeSpan.FromSeconds(5),
            })))
            .AddSingleton(sp => new LlmProxyService(sp.GetRequiredService<ILaunchFiles>(), sp.GetRequiredService<AlertingQuotaStore>(),
                sp.GetRequiredService<HttpMessageInvoker>(), Reader(pointers, sp.GetRequiredService<ILaunchSecrets>(), sp.GetRequiredService<IConnectionSecrets>()),
                sp.GetRequiredService<ILogger<LlmProxyService>>(), static events => new ProxyUsage(events), sp.GetRequiredService<TimeProvider>()))
            .AddSingleton(sp => new ProxyListener(sp.GetRequiredService<LlmProxyService>(),
                sp.GetRequiredService<TelemetryDatabase>().InitializeAsync,
                port => sp.GetRequiredService<LauncherOptions>().ProxyPort = provider => pointers.ContainsKey(provider) ? port : null,
                LoopbackBuilder.Create))
            .AddHostedService(static sp => sp.GetRequiredService<ProxyListener>());
        return null;
    }

    private static bool Add(Dictionary<string, SecretPointer> pointers, string provider, string? value)
    {
        if (value is null)
        {
            return true;
        }

        var parsed = SecretPointer.Parse(value);
        if (parsed.IsError)
        {
            return false;
        }

        pointers.Add(provider, parsed.Value);
        return true;
    }

    private static Func<string, string, CancellationToken, Task<string?>> Reader(Dictionary<string, SecretPointer> pointers,
        ILaunchSecrets launches, IConnectionSecrets credentials) => (launch, provider, _) =>
    {
        if (!pointers.TryGetValue(provider, out var pointer) ||
            !launches.For(LaunchId.From(launch)).ContainsKey(LauncherOptions.ProxyVariable(provider)))
        {
            return Task.FromResult<string?>(null);
        }

        var result = credentials.Read(pointer);
        return Task.FromResult(result.IsSuccess && !(result.Value.ExpiresAt <= DateTimeOffset.UtcNow) ? result.Value.AccessToken : null);
    };
}
