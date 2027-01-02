using Aw.CodeIndex.Features;
using Aw.CodeIndex.Infrastructure;
using Aw.Connectors.Features;
using Aw.Connectors.Infrastructure;
using Aw.Context.Core;
using Aw.Context.Core.Models;
using Aw.Context.Features;
using Aw.Context.Infrastructure;
using Aw.Kernel.Telemetry;
using Aw.RemoteLink.Features;
using Aw.RemoteLink.Infrastructure;
using Aw.Scrub;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Core.Jobs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Registration;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Features;
using Aw.Sindri.Host.Evolution;
using Aw.Sindri.Host.Executor;
using Aw.Sindri.Host.Forge;
using Aw.Sindri.Host.Models;
using Aw.Sindri.Host.Registration;
using Aw.Sindri.Host.Scrub;
using Aw.Sindri.Host.Workshop;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Confinement;
using Aw.Sindri.Infrastructure.Registration;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Infrastructure.Workflows.DevServer;
using Aw.Transcripts.Infrastructure;
using Aw.Workshop.Core;
using Aw.Workshop.Core.Registration;
using Aw.Workshop.Features;
using Aw.Workshop.Infrastructure.Registration;

namespace Aw.Sindri.Host;

/// <summary>The one composition root, shared by Program.cs and the DI validation test: only the projects' Add…() calls, the clock and the JSON options.</summary>
internal static partial class Composition
{
    /// <summary>The child-process factory, for the Host code that starts a process but may not use Infrastructure itself.</summary>
    /// <param name="fileName">The executable.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <returns>The start info with the pod-mode child environment applied.</returns>
    internal static System.Diagnostics.ProcessStartInfo StartChild(string fileName, IEnumerable<string>? arguments = null) =>
        ChildEnvironment.Start(fileName, arguments);

    /// <summary>Ends this process at once with <paramref name="code"/> (the platform's '_exit'): serve's last resort.</summary>
    /// <param name="code">The exit code.</param>
    internal static void EndProcess(int code) => Libc.EndProcess(code);

    /// <summary>The state directory (AW_SINDRI_HOME or its default), for the Host code that runs before or beside the container.</summary>
    /// <param name="environment">Reads an environment variable.</param>
    /// <returns>The directory's path.</returns>
    internal static string StateHome(Func<string, string?> environment) => SettingsFromEnvironment.Read(environment).Home;

    /// <summary>Creates a folder only the owner can open (Infrastructure's), for the Host code that runs before or beside the container.</summary>
    /// <param name="path">The folder.</param>
    internal static void OwnerFolder(string path) => OwnerOnly.EnsureDirectory(path);

    /// <summary>
    /// Sindri's telemetry options. ASP.NET Core and the generic host log at warning and above unless AW_LOG_LEVEL asks for debug or trace: at information they wrote
    /// four lines for each request, and the app, the session wrappers and the agents ask all day (#5742: 88% of a 1 GB serve.log).
    /// </summary>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="clock">The clock.</param>
    /// <returns>The options.</returns>
    internal static TelemetryOptions Telemetry(Func<string, string?> environment, TimeProvider clock) =>
        TelemetryOptions.FromEnvironment("sindri", environment, clock) with { QuietCategories = ["Microsoft.AspNetCore", "Microsoft.Hosting"] };

    internal static IServiceCollection Compose(IServiceCollection services, Func<string, string?> environment, TimeProvider clock)
        => ComposeWith(services, environment, clock, SindriInfrastructureServiceCollectionExtensions.CreateSecretPointers(environment, clock));

    // One resolver for Sindri and for Context: it remembers keychain answers, so a second one would keep a token the first one was told to drop.
    private static IServiceCollection ComposeWith(IServiceCollection services, Func<string, string?> environment, TimeProvider clock, ISecretPointers secrets)
        => services
            .AddSingleton(clock)
            .AddSingleton<Func<string, IEnumerable<string>, IReadOnlyDictionary<string, string?>?, System.Diagnostics.ProcessStartInfo>>(ChildEnvironment.Start)
            .AddSingleton<Endpoints.HandoffRateLimit>().AddSingleton<Endpoints.IHandoffPeer, Endpoints.ConnectionHandoffPeer>()   // where POST /sindri/handoff came from (#2258 PR 12)
            .AddSingleton(SindriJson.CreateOptions())
            .AddKernelTelemetry(Telemetry(environment, clock))   // JSON lines on stderr (AW_LOG_LEVEL); exports off
            .AddSindriCore()
            .AddSindriFeatures()
            .AddSindriInfrastructure(environment, secrets).AddDomainPorts()
            .AddWorkshopServices(environment)
            .AddProfileRecheck()   // wraps the profile writer ports Infrastructure just registered: Sindri's own writes record a profile check at once (#1826)
            .AddSindriPlatformSandbox(environment)   // SB-5a: the one switch (bubblewrap on Linux, UnavailableSandbox elsewhere)
            .AddSindriWorkflows(environment, ChildEnvironment.Start)   // the Temporal dev server serve keeps beside itself (engine spec rev 8 §0), the worker and 'workflow complete'
            .AddContextCore()
            .AddContextFeatures()
            .AddContextInfrastructure(ContextEnvironment(environment, secrets))   // context engine: $AW_SINDRI_HOME/context (compose edge); pointers resolve here
            .AddCodeIndexFeatures().AddRemoteConnect(environment)
            .AddCodeIndexInfrastructure(environment)   // the code index: $AW_SINDRI_HOME/code-index (compose edge)
            .AddTranscriptsInfrastructure(environment)   // the local agent transcripts (compose edge): ~/.claude, ~/.codex, ~/.cursor and the agent homes, read-only
            .AddSlackConnectorFactory()
            .AddGitHubConnectorFactory()   // the source readers are built per token (owned-index spec §9.2), so only the factory; the Host adapter over IConnector is IndexSources/ConnectorFeed
            .AddConnectorsInfrastructure(environment)
            .AddContextLabeling()   // the labeling pass over IModelPort; a build asks it only when the approved profile turns 'context.labeling' on
            .AddSingleton<IApprovedModels, ApprovedModels>()   // 'context.models' of the approved profile, read once per approved hash (model routing spec §4)
            .AddSingleton<IModelCallLog, LedgerModelCallLog>()   // the router's 'context.model.called' event, as service:context, best effort
            .AddSingleton(sp => new JudgeCatalog(environment, sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<System.Text.Json.JsonSerializerOptions>()))   // Judge's provider catalog, built on first use; the router and the doctor's context:models row share it
            .AddSingleton<IModelPort>(sp => new RoutedModelPort(sp.GetRequiredService<JudgeCatalog>().Get,
                sp.GetRequiredService<IApprovedModels>(), sp.GetRequiredService<IJobContextAccessor>(), sp.GetRequiredService<IModelCallLog>(), sp.GetRequiredService<Kernel.Ids.IIdGenerator>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IModelCatalog>()))
            .AddScoped<IWorkflowChecker, ProfileWorkflowChecker>().AddScoped<WorkflowChangeLog>()   // the workflow write slices (#2258, PR 8b): the validator with this Sindri's blocks and repos, and the lifecycle events
            .AddSingleton<CorpusAgentLastMessage>().AddSingleton<IAgentLastMessage>(static sp => sp.GetRequiredService<CorpusAgentLastMessage>()).AddSingleton<IAgentConversations>(static sp => sp.GetRequiredService<CorpusAgentLastMessage>()).AddSingleton<Core.Mate.IMateTranscript, CorpusMateTranscript>()   // the chat with the Mate (issue 5668)
            .AddSingleton<IGraphTranscriptPort, CorpusTranscriptPort>()   // the transcript blocks (issue 3787): the corpus AddTranscriptsInfrastructure registered, read-only
            .AddSingleton<IGraphModelPort, GraphModelPortAdapter>().AddSingleton<INotifyPort, LedgerNotifyPort>()   // the prompt and notify blocks of the graph engine (#2258, PR 6): the routed model port and a 'workflow.notify' event
            .AddSingleton<IQuestionPort, LedgerQuestionPort>()   // the ask_owner block (#2258, PR 9): a 'workflow.question' event
            .AddChoicePort(environment)   // the Jev label pick: IChoicePort over the judge's batch classifier, and the route's prompt budget (model routing spec §6.7)
            .AddScoped<IDoctorChecks>(sp => new ModelPickDoctorChecks(sp.GetRequiredService<IModelPickSettings>(), environment))   // the 'model:pick' row (model-pick spec 8)
            .AddScoped<IDoctorChecks>(sp => new ModelRoutingDoctorChecks(sp.GetRequiredService<IApprovedModels>(), sp.GetRequiredService<IModelCatalog>(), () => RoutedModelPort.InstalledHarnesses(sp.GetRequiredService<JudgeCatalog>().Get()), HarnessLogins.Of(environment)))   // the 'context:models' row (model routing spec 8.4)
            .AddScrub(static async (repository, arguments, cancellationToken) =>
            {
                var run = await GitProcess.Run(repository, arguments, cancellationToken).ConfigureAwait(false);
                return new ScrubGitRun(run.Exit, run.Output, run.Error);
            })   // the secret scan and the pre-commit hook (Aw.Scrub) over Infrastructure's git runner
            .AddPullRequests(environment)   // IPullRequests over the forge the approved profile names (workflow.forge; compose edge to Aw.Forge.Infrastructure in Forge/ForgeAdapters)
            .AddScoped<IDoctorChecks, ForgeHostsDoctorChecks>().AddScoped<IDoctorChecks, Skills.SkillsDoctorChecks>()   // the 'forge:hosts' row (issue 6849) and the 'skills:' rows (skill flows spec §3.2)
            .AddEvolution(environment, StartChild).AddSindriHost().AddSindriRemote(environment, StateHome(environment), StartChild).AddMateForwarder()
            .AddScoped<IDoctorChecks>(_ => CodexHooks.CodexTrustDoctorChecks.Of(environment))   // the 'codex-hooks-trust' row
            .AddExecutorChecks(environment);

    private static IServiceCollection AddExecutorChecks(this IServiceCollection services, Func<string, string?> environment)
        => services
            .AddSingleton(sp => new ExecutorSettings(sp.GetRequiredService<SindriSettings>().Home, ExecutorSettings.DataDirOf(environment)))
            .AddScoped<IDoctorChecks>(sp => new ExecutorDoctorChecks(   // the 'executor' row (#5510): none unless scripts/install-executor.sh turned the gateway on
                sp.GetRequiredService<ExecutorSettings>(), ExecutorDoctorChecks.LoopbackClient));

    private static IServiceCollection AddDomainPorts(this IServiceCollection services)
        => services
            .AddSingleton<Core.Sandbox.ILearnHistory, Sandbox.LedgerLearnHistoryAdapter>()
            .AddSingleton<Core.Sandbox.Denials.ILaunchOwners, Sandbox.LedgerLaunchOwnersAdapter>()
            .AddSingleton<ILaunchStop>(static sp => sp.GetRequiredService<ILauncher>())
            .AddSingleton<Core.Launches.ILaunchSignals>(static sp => sp.GetRequiredService<Core.Launches.ILaunchFiles>())
            .AddSingleton<Core.Launches.ILaunchSecretVerifier>(static sp => sp.GetRequiredService<Core.Launches.ILaunchFiles>())
            .AddSingleton<Core.Sandbox.ILaunchSandboxContext, Sandbox.LaunchSandboxContext>()
            .AddSingleton<Core.Views.IViewLookup>(static sp => sp.GetRequiredService<Core.Views.IViewReader>())
            .AddSingleton<Core.Views.IBoardViewReader>(static sp => sp.GetRequiredService<Core.Views.IViewReader>())
            .AddSingleton<Core.Ledger.IBoardLedger>(static sp => sp.GetRequiredService<Core.Ledger.ILedgerStore>())
            .AddSingleton<ICardWakeHistory, Boards.BoardWakeHistoryAdapter>();

    private static IServiceCollection AddWorkshopServices(this IServiceCollection services, Func<string, string?> environment)
        => services
            .AddSingleton<IWorkshopOrigins, GitWorkshopOrigins>()
            .AddScoped<IProofApps, WorkshopProofApps>()
            .AddWorkshopCore()
            .AddWorkshop()
            .AddWorkshopInfrastructure(environment, StateHome(environment));

    /// <summary>What 'sindri remote connect' needs (compose edge).</summary>
    private static IServiceCollection AddRemoteConnect(this IServiceCollection services, Func<string, string?> environment)
        => services
            .AddRemoteLinkAnswers()
            .AddRemoteLinkForwardedHttp(SindriRoutes.RemoteService, SindriRoutes.AppReady, SindriRoutes.AppPair, SindriRoutes.Ping)
            .AddRemoteLinkOpenSshInfrastructure(Infrastructure.Tunnel.TunnelSettings.ConfigFile(environment));   // 'sindri remote connect' (compose edge)

    /// <summary>
    /// The CLI's client composition (#3727): what a verb that only calls the running control plane resolves (the clock, the
    /// JSON options, telemetry and Infrastructure's client adapters). <see cref="Compose"/> holds the same adapters, so a
    /// client verb behaves the same in either; CommandTable picks this one for the verbs in CliCompositions.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="clock">The clock.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection ComposeClient(IServiceCollection services, Func<string, string?> environment, TimeProvider clock)
        => services
            .AddSingleton(clock)
            .AddSingleton<Func<string, IEnumerable<string>, IReadOnlyDictionary<string, string?>?, System.Diagnostics.ProcessStartInfo>>(ChildEnvironment.Start)
            .AddSingleton(SindriJson.CreateOptions())
            .AddDeferredKernelTelemetry(Telemetry(environment, clock))   // a client verb neither logs nor starts a span, so nothing starts until needed (#3727); an unknown AW_LOG_LEVEL still warns at once, as Compose's does
            .AddSindriClientInfrastructure(environment);

    /// <summary>
    /// The environment function Composition passes to AddContextInfrastructure (context spec §4 "Secrets"): a name that is a
    /// secret pointer (keychain:, env:, op:, file:) resolves here, in Sindri Host, so Aw.Context never resolves pointers or
    /// reads the keychain; every other name reads <paramref name="environment"/>.
    /// </summary>
    /// <param name="environment">The process environment (Environment.GetEnvironmentVariable in Program.cs, a lambda in tests).</param>
    /// <param name="secrets">The process's one resolver.</param>
    /// <returns>The wrapped environment function.</returns>
    internal static Func<string, string?> ContextEnvironment(Func<string, string?> environment, ISecretPointers secrets)
        => SecretPointerEnvironment.Over(environment, secrets);
}
