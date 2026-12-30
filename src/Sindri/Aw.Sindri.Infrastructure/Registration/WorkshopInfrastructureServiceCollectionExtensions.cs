using System.Text.Json;
using Aw.Redaction;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Core.Workshop.Learn;
using Aw.Sindri.Core.Workshop.Proxy;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Workshop;
using Aw.Sindri.Infrastructure.Workshop.Learn;
using Aw.Sindri.Infrastructure.Workshop.Proxy;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.Registration;

/// <summary>Registers the workshop adapters (issue 7047).</summary>
internal static class WorkshopInfrastructureServiceCollectionExtensions
{
    /// <summary>Adds the reader of the repo's file, the store of the approvals and the runner.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable of Sindri.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddWorkshopInfrastructure(this IServiceCollection services, Func<string, string?> environment) => services
        .AddSingleton<IWorkshopFiles, FileWorkshopFiles>().AddSingleton<IWorkshopOrigins, GitWorkshopOrigins>()
        .AddSingleton<IWorkshopDrafts, FileWorkshopDrafts>()
        .AddSingleton(static sp => new WorkshopFactStore(sp.GetRequiredService<ISindriHome>().Path, sp.GetRequiredService<JsonSerializerOptions>()))
        .AddSingleton<IWorkshopRouteProber, WorkshopRouteProber>()
        .AddSingleton<IWorkshopApprovals>(static sp => new FileWorkshopApprovals(sp.GetRequiredService<ISindriHome>().Path))
        .AddSingleton<IWorkshopRunner>(sp => new WorkshopRunner(new WorkshopRunParts(
            new WorkshopRunRecords(sp.GetRequiredService<ISindriHome>().Path), Processes(), new WorkshopPortPool(), sp.GetRequiredService<ITextScrubber>(), WorkshopLimits.Default,
            sp.GetRequiredService<TimeProvider>(), WorkshopEnvironment.Read(environment), sp.GetRequiredService<IWorkshopRouteProber>())))
        .AddSingleton<IWorkshopProxy>(static sp => new LoopbackWorkshopProxy(sp.GetRequiredService<TimeProvider>(), Redactor.Default));

    internal static IWorkshopProcesses Processes() =>
        OperatingSystem.IsMacOS() ? new PsWorkshopProcesses(new MacToolRunner(TimeSpan.FromSeconds(5)), OwnUid.Read(), WorkshopAnswers.Open) : new ProcWorkshopProcesses();
}
