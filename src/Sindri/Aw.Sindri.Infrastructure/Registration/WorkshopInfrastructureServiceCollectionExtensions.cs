using System.Text.Json;
using Aw.Redaction;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Core.Workshop.HttpSurface;
using Aw.Sindri.Core.Workshop.Learn;
using Aw.Sindri.Core.Workshop.McpClient;
using Aw.Sindri.Core.Workshop.Otel;
using Aw.Sindri.Core.Workshop.Proxy;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Workshop;
using Aw.Sindri.Infrastructure.Workshop.HttpSurface;
using Aw.Sindri.Infrastructure.Workshop.Learn;
using Aw.Sindri.Infrastructure.Workshop.McpClient;
using Aw.Sindri.Infrastructure.Workshop.Otel;
using Aw.Sindri.Infrastructure.Workshop.Proxy;
using Aw.Sindri.Infrastructure.Workshop.Tools;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.Registration;

/// <summary>Registers the workshop adapters (issue 7047).</summary>
internal static class WorkshopInfrastructureServiceCollectionExtensions
{
    /// <summary>Adds the reader of the repo's file, the store of the approvals, the runner, the HTTP surface transport, the outbound MCP client, the OTLP receiver, and the workshop tool store.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable of Sindri.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddWorkshopInfrastructure(this IServiceCollection services, Func<string, string?> environment) => services
        .AddSingleton<IWorkshopFiles, FileWorkshopFiles>().AddSingleton<IWorkshopOrigins, GitWorkshopOrigins>()
        .AddSingleton<IWorkshopDrafts, FileWorkshopDrafts>()
        .AddSingleton(static sp => new WorkshopFactStore(sp.GetRequiredService<ISindriHome>().Path, sp.GetRequiredService<JsonSerializerOptions>()))
        .AddSingleton<IWorkshopRouteProber, WorkshopRouteProber>()
        .AddSingleton<IWorkshopApprovals>(static sp => new FileWorkshopApprovals(sp.GetRequiredService<ISindriHome>().Path))
        .AddSingleton<IHttpSurfaceTransport>(static sp => new LoopbackHttpSurfaceTransport(sp.GetRequiredService<TimeProvider>()))
        .AddSingleton<IRepoMcpDiscovery, RepoMcpDiscovery>()
        .AddSingleton<IMcpServerApprovalStore>(static sp => new McpServerApprovalStore(sp.GetRequiredService<ISindriHome>().Path))
        .AddSingleton<IOutboundMcpClient>(static sp => new OutboundMcpClient(sp.GetRequiredService<IMcpServerApprovalStore>()))
        .AddSingleton<IWorkshopToolStore>(static sp => new FileWorkshopToolStore(sp.GetRequiredService<ISindriHome>().Path))
        .AddSingleton<IWorkshopOtelReceiver>(static _ => new LoopbackOtelReceiver())
        .AddSingleton<IWorkshopProxy>(static sp => new LoopbackWorkshopProxy(sp.GetRequiredService<TimeProvider>(), Redactor.Default))
        .AddSingleton(sp => new WorkshopRunner(new WorkshopRunParts(
            new WorkshopRunRecords(sp.GetRequiredService<ISindriHome>().Path), Processes(), new WorkshopPortPool(), sp.GetRequiredService<ITextScrubber>(),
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
