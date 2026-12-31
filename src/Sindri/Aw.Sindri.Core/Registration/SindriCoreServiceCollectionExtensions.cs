using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Items;
using Aw.Sindri.Core.Jobs;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.ModelHistory;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Projects;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Todos;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Workflow.Blocks;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Core.Workshop.HttpSurface;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Core.Registration;

/// <summary>Registers Aw.Sindri.Core's types.</summary>
public static class SindriCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the Sindri domain services: the control plane's event scope and factory, the caller of the code running now,
    /// the lease and human token this process holds, the Temporal runtime serve keeps, the projector's progress (status,
    /// rebuild control and feed) and its projections, the registry's approve and revoke planners, its reader and its
    /// event appender, and the approved recipes the engine reads over the registry.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddSindriCore(this IServiceCollection services)
        => services
            .AddSingleton(EventScope.ControlPlane)
            .AddSingleton<EventFactory>()
            .AddSingleton<ICallerContextAccessor, AsyncLocalCallerContextAccessor>()
            .AddSingleton<IJobContextAccessor, AsyncLocalJobContextAccessor>()
            .AddSingleton<HeldLease>()
            .AddSingleton<LiveSchedule>()
            .AddSingleton<TemporalRuntime>()
            .AddSingleton<HeldHumanToken>()
            .AddSingleton<BlockCatalog>()
            .AddSingleton<ILedgerSignal, LedgerSignal>()
            .AddSingleton<IStreamSlots, StreamSlots>()
            .AddSingleton<Remote.RemoteConnections>()
            .AddSingleton<Remote.RemoteTickets>()
            .AddSingleton<Remote.RemoteWrongCodes>()
            .AddSingleton<Remote.IOwnerDevices, Remote.PairedOwnerDevices>()
            .AddScoped<CallerEventView>()
            .AddSingleton<EffectiveForge>()
            .AddSingleton<IItemRepos, LedgerItemRepos>()
            .AddSingleton<ProjectorProgress>()
            .AddSingleton<IProjectorStatus>(static sp => sp.GetRequiredService<ProjectorProgress>())
            .AddSingleton<IProjectorControl>(static sp => sp.GetRequiredService<ProjectorProgress>())
            .AddSingleton<IProjectorFeed>(static sp => sp.GetRequiredService<ProjectorProgress>())
            .AddProjections()
            .AddSingleton<ILaunchViews, LaunchViews>()
            .AddSingleton<ILaunchEfforts, LedgerLaunchEfforts>()
            .AddSingleton<LaunchLiveness>()
            .AddSingleton<UsageSamples>()
            .AddScoped<ReportedIdAdmission>()
            .AddScoped<LaunchSessionEvents>()
            .AddScoped<LaunchRevival>()
            .AddSingleton<IHttpSurfaceRunner, HttpSurfaceRunner>()
            .AddSingleton<WorkshopToolAuth>()
            .AddSandboxCore();

    /// <summary>The views' projections, in the order the projector folds them.</summary>
    private static IServiceCollection AddProjections(this IServiceCollection services)
        => services
            .AddSingleton<IProjection, ServicesProjection>()
            .AddSingleton<IProjection, ProfileProjection>()
            .AddSingleton<IProjection, RequestsProjection>()
            .AddSingleton<IProjection, ItemsProjection>()
            .AddSingleton<IProjection, ItemAliasesProjection>()
            .AddSingleton<IProjection, ItemLinksProjection>()
            .AddSingleton<IProjection, ItemTimelineProjection>()
            .AddSingleton<IProjection, NeedsYouProjection>()
            .AddSingleton<IProjection, JobsProjection>()
            .AddSingleton<IProjection, LaunchesProjection>()
            .AddSingleton<IProjection, ModelHistoryProjection>()
            .AddSingleton<IProjection, CodeIndexProjection>()
            .AddSingleton<IProjection, ProjectsProjection>()
            .AddSingleton<IProjection, RunsProjection>()
            .AddSingleton<IProjection, TodosProjection>()
            .AddSingleton<IProjection, HomeProjection>()
            .AddSingleton<IProjection, BoardsProjection>()
            .AddSingleton<IProjection, BoardCardsProjection>()
            .AddSingleton<BoardReplyHistory>()
            .AddSingleton<IProjection, Triage.InboxTriageProjection>();

    /// <summary>
    /// The sandbox port and the credential registry (sandbox spec SB12, SB18). The product registers only <see cref="UnavailableSandbox"/> until SB-5a; test hosts replace it
    /// with the Testing sandboxes. Credential adapters are registered by SB-2 (owner-copy) and SB-8 (separate-login).
    /// </summary>
    private static IServiceCollection AddSandboxCore(this IServiceCollection services)
        => services
            .AddSingleton<ISandbox, UnavailableSandbox>()
            .AddSingleton<ModelCredentialSources>();
}
