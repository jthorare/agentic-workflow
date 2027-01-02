using System.Text.Json;
using Aw.Kernel.Ids;
using Aw.Redaction;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Challenges;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.OAuth;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.EngineReads;
using Aw.Sindri.Core.Evolve;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Docs;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Judge;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Leftovers;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Locks;
using Aw.Sindri.Core.Mcp;
using Aw.Sindri.Core.Memory;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Core.ModelHistory;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Resources;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Denials;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Toolkits;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.WaitingNotices;
using Aw.Sindri.Core.Workflow.Blocks;
using Aw.Sindri.Core.Workflow.Engine.Effects;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Confinement;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Infrastructure.Worktrees;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Infrastructure.Registration;

/// <summary>Registers Aw.Sindri.Launch's adapters: the launcher and its hosts, the session collector, the worktrees and the watch over each session's scope.</summary>
public static class SindriLaunchServiceCollectionExtensions
{
    /// <summary>Adds the launch adapters. They read the ledger, the views and the profile through the ports that AddSindriInfrastructure registers. AddSindriPlatformSandbox adds the sandbox step.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable (Environment.GetEnvironmentVariable in Program.cs, a lambda in tests).</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddSindriLaunch(this IServiceCollection services, Func<string, string?> environment)
    {
        var folders = SindriFolders.Read(environment);
        return services
            .AddSindriSessions(environment, folders)
            .AddSingleton<Core.Sessions.IRexWallSync>(new Boards.RexCliWallSync(new ProcessToolRunner(), environment))
            .AddSingleton<Core.Sessions.IRexWallRestore>(new Boards.RexCliWallRestore(new ProcessToolRunner(), environment))
            .AddSingleton<Core.Attachments.IAgentScreen, Attachments.AgentScreen>()
            .AddSindriLauncher(environment, folders)
            .AddSingleton<IPrHead, GitPrHead>()
            .AddSingleton<IPrepareSource, GitPrepareSource>()
            // <real home>/cache/prepare/<key>/ (sandbox spec 3.8)
            .AddSingleton<IPrepareCache>(sp =>
                new FilePrepareCache(Path.Combine(sp.GetRequiredService<ISindriHome>().Path, "cache", "prepare"), new ProcessToolRunner()))
            .AddSingleton<IModelPickSettings, ProfileModelPickSettings>()
            .AddSingleton<IModelPickHistory, ModelPickHistoryAdapter>()
            .AddSingleton<IHostLoad>(static sp =>
                new HostLoadReader(HostCounters.Read, sp.GetRequiredService<ISlotWaits>().WaitingJobs, sp.GetRequiredService<TimeProvider>()))
            .AddWorktreeAdapters()
            .AddScopeWatch();
    }

    /// <summary>The git worktrees, what they hold and what is known about them.</summary>
    private static IServiceCollection AddWorktreeAdapters(this IServiceCollection services) => services
            // the latter is the collision radar's diff and status read (#5511 PR 4)
            .AddSingleton<ITrackedFiles, GitTrackedFiles>().AddSingleton<IWorktreeChanges, GitWorktreeChanges>()
            // per-run worktrees (engine spec §6.5)
            .AddSingleton<IWorktrees, GitWorktrees>()
            // D13: the worktrees 'sindri worktree' made, a file under <home>/worktrees
            .AddSingleton<IWorktreeRegistry>(static sp =>
                new ForgettingWorktreeRegistry(new FileWorktreeRegistry(Path.Combine(sp.GetRequiredService<ISindriHome>().Path, "worktrees", "registry.json")),
                    sp.GetRequiredService<IWorktreeStates>()))
            // issue 5042: folder sizes measured in the background, in memory
            .AddSingleton<IWorktreeSizes>(static sp => new WorktreeSizeCache(sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<IWorktreeStates, WorktreeStateCache>()   // issue 6005: tree states in memory, git behind the list
            .AddSingleton<IBuildOutput, SdkBuildOutput>()   // issue 7651: the build output of finished worktrees
            .AddSingleton<IWorktreeInspector, GitWorktreeInspector>()   // D13: git status, merged branches, orphans and the process scan, read-only
            .AddSingleton<Core.Graph.Resume.IWorktreeBranchReader, GitWorktreeBranchReader>();

    /// <summary>SB-3a: what 'session wrap --limits' watches a session's systemd scope through (systemctl --user and the cgroup files).</summary>
    private static IServiceCollection AddScopeWatch(this IServiceCollection services) => services.AddScopeWatch(OperatingSystem.IsMacOS());

    /// <summary>The scope watch with its platform chosen by <paramref name="mac"/>: systemd and cgroup files, or (macOS) the process-group files.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="mac">Whether this is macOS.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddScopeWatch(this IServiceCollection services, bool mac) =>
        services.AddScopePorts(mac)
            // SB-4b: the launcher's denials folder
            .AddSingleton<IDenialFiles>(static sp =>
                new DiskDenialFiles(sp.GetRequiredService<LauncherOptions>().LaunchDirectory, sp.GetRequiredService<JsonSerializerOptions>()))
            .AddSingleton<ISessionSandboxes>(static sp => new DiskSessionSandboxes(
                // SB-6a: a session row's sandbox
                sp.GetRequiredService<LauncherOptions>().LaunchDirectory, sp.GetRequiredService<JsonSerializerOptions>(), sp.GetRequiredService<ICgroupStats>(),
                    PlatformSandboxServiceCollectionExtensions.SliceRelativePath(OwnUid.Read())));

    /// <summary>systemd and cgroup files on Linux; on macOS (SB-9c) the process group's files, one object for the scope control and the memory kills.</summary>
    private static IServiceCollection AddScopePorts(this IServiceCollection services, bool mac) => mac
        ? services
            .AddSingleton(static sp => new ProcessGroupScopeControl(ProcessGroupFiles.Directory(sp.GetRequiredService<LauncherOptions>().LaunchDirectory)))
            .AddSingleton<IScopeControl>(static sp => sp.GetRequiredService<ProcessGroupScopeControl>())
            .AddSingleton<IMemoryKills>(static sp => sp.GetRequiredService<ProcessGroupScopeControl>())
            .AddSingleton<IScopeRelease>(static sp => sp.GetRequiredService<ProcessGroupScopeControl>())
            .AddSingleton<ICgroupStats>(static _ => new ProcessGroupStats(new SandboxProcesses(), footprint: new LibprocPhysFootprint()))
        : services.AddSingleton<IScopeControl>(static _ => new SystemctlScopeControl(new SandboxProcesses())).AddSingleton<ICgroupStats, CgroupFiles>();
}
