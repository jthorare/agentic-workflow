using System.Text.Json;
using Aw.Redaction;
using Aw.Workshop.Core;
using Aw.Workshop.Core.HttpSurface;
using Aw.Workshop.Core.Learn;
using Aw.Workshop.Core.McpClient;
using Aw.Workshop.Core.Otel;
using Aw.Workshop.Core.Proxy;
using Aw.Workshop.Infrastructure.HttpSurface;
using Aw.Workshop.Infrastructure.Learn;
using Aw.Workshop.Infrastructure.McpClient;
using Aw.Workshop.Infrastructure.Otel;
using Aw.Workshop.Infrastructure.Proxy;
using Aw.Workshop.Infrastructure.Tools;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Workshop.Infrastructure.Registration;

/// <summary>Registers the workshop adapters (issue 7047).</summary>
public static class WorkshopInfrastructureServiceCollectionExtensions
{
    /// <summary>Adds the reader of the repo's file, the store of the approvals, the runner, the HTTP surface transport, the outbound MCP client, the OTLP receiver, and the workshop tool store.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable of Sindri.</param>
    /// <param name="home">The directory holding approvals and run records.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddWorkshopInfrastructure(this IServiceCollection services, Func<string, string?> environment, string home) => services
        .AddSingleton<IWorkshopFiles, FileWorkshopFiles>()
        .AddSingleton<IWorkshopDrafts, FileWorkshopDrafts>()
        .AddSingleton(sp => new WorkshopFactStore(home, sp.GetRequiredService<JsonSerializerOptions>()))
        .AddSingleton<IWorkshopRouteProber, WorkshopRouteProber>()
        .AddSingleton<IWorkshopApprovals>(_ => new FileWorkshopApprovals(home))
        .AddSingleton<IHttpSurfaceTransport>(static sp => new LoopbackHttpSurfaceTransport(sp.GetRequiredService<TimeProvider>()))
        .AddSingleton<IRepoMcpDiscovery, RepoMcpDiscovery>()
        .AddSingleton<IMcpServerApprovalStore>(_ => new McpServerApprovalStore(home))
        .AddSingleton<IOutboundMcpClient>(static sp => new OutboundMcpClient(sp.GetRequiredService<IMcpServerApprovalStore>()))
        .AddSingleton<IWorkshopToolStore>(_ => new FileWorkshopToolStore(home))
        .AddSingleton<IWorkshopOtelReceiver>(static _ => new LoopbackOtelReceiver())
        .AddSingleton<IWorkshopProxy>(static sp => new LoopbackWorkshopProxy(sp.GetRequiredService<TimeProvider>(), Redactor.Default))
        .AddSingleton(sp => new WorkshopRunner(new WorkshopRunParts(
            new WorkshopRunRecords(home), Processes(), new WorkshopPortPool(), Redactor.Default,
                WorkshopLimits.Default,
            sp.GetRequiredService<TimeProvider>(), WorkshopEnvironment.Read(environment), sp.GetRequiredService<IWorkshopRouteProber>(),
            sp.GetRequiredService<IWorkshopProxy>(), sp.GetRequiredService<IWorkshopOtelReceiver>())))
        .AddSingleton<IWorkshopRunner>(static sp => sp.GetRequiredService<WorkshopRunner>())
        .AddSingleton<IWorkshopXraySource>(static sp => sp.GetRequiredService<WorkshopRunner>())
        .AddSingleton<IWorkshopFrontDoor>(static sp => sp.GetRequiredService<WorkshopRunner>());

    internal static IWorkshopProcesses Processes() =>
        OperatingSystem.IsMacOS() ? new PsWorkshopProcesses(new MacToolRunner(TimeSpan.FromSeconds(5)), OwnUid.Read(),
            WorkshopAnswers.Open) : new ProcWorkshopProcesses();
}
