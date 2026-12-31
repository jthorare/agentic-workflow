using System.Text.Json;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Ports;
using Aw.Meta.Infrastructure.Build;
using Aw.Meta.Infrastructure.Config;
using Aw.Meta.Infrastructure.Files;
using Aw.Meta.Infrastructure.Processes;
using Aw.Meta.Infrastructure.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Meta.Infrastructure;

/// <summary>Registers Aw.Meta.Infrastructure's adapters and settings. A second technology for a port gets its own AddMeta&lt;Tech&gt;Infrastructure method.</summary>
public static class MetaInfrastructureServiceCollectionExtensions
{
    private const string DefaultLogFile = "log.md";

    /// <summary>
    /// Adds the Meta adapters and their settings: the SQLite stores over $AW_STATE_DIR/meta/meta.db, the team config file
    /// (which needs the host's JsonSerializerOptions registered), the transcript reader, the sessions directory, the host's
    /// process table and resources (/proc on Linux, sysctl, vm_stat and ps on macOS), the process command runner and the running log (the config's log path, else log.md in the state directory).
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable (Environment.GetEnvironmentVariable in Program.cs, a lambda in tests).</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddMetaInfrastructure(this IServiceCollection services, Func<string, string?> environment)
    {
        var settings = SettingsFromEnvironment.Read(environment);
        return services
            .AddSingleton(settings)
            .AddSingleton(settings.Paths)
            .AddSingleton(settings.Layout)
            .AddSingleton(environment("AW_META_UNDELIVERED_MINUTES") is { } minutes && int.TryParse(minutes, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var limit) && limit > 0
                ? new LaneHealthOptions(TimeSpan.FromMinutes(limit))
                : LaneHealthOptions.Default)
            .AddSingleton(sp => new MetaDatabase(MetaDatabase.OptionsFor(settings.StateDirectory), sp.GetRequiredService<TimeProvider>()))
            .AddSqliteStores()
            .AddScoped<IMetaConfig>(sp =>
                new FileMetaConfig(settings.ConfigPath, new JsonSerializerOptions(sp.GetRequiredService<JsonSerializerOptions>()) { WriteIndented = true }))
            .AddSingleton<ITranscriptReader, FileTranscriptReader>()
            .AddScoped<ILaneSessions>(sp =>
                new PaneLaneSessions(sp.GetRequiredService<ILanePane>(), sp.GetRequiredService<IProcessTable>(), settings.SessionsDirectory))
            .AddSingleton(new ClaudeProjectsTranscripts(Path.Combine(settings.Paths.Home, ".claude", "projects")))
            .AddSingleton<IClaudeTranscripts>(sp => sp.GetRequiredService<ClaudeProjectsTranscripts>())
            .AddSingleton<ITranscriptLocator>(sp => sp.GetRequiredService<ClaudeProjectsTranscripts>())
            .AddCodexFiles(settings.Paths.Home)
            .AddSingleton<IDigestFiles, FileDigestFiles>()
            .AddSingleton<ILaneFiles>(new DirectoryLaneFiles(settings.LaneSessionsDirectory))
            .AddScoped<ILanePane>(sp =>
                new TmuxLanePane(sp.GetRequiredService<ICommandRunner>(), settings.Tmux, settings.TmuxSocket, sp.GetRequiredService<IMetaConfig>(),
                    sp.GetRequiredService<IDelay>()))
            .AddScoped<ISessionDirectory>(sp => new LaneSessionDirectory(
                new DirectorySessionDirectory(
                    settings.SessionsDirectory,
                    sp.GetRequiredService<IProcessLiveness>()),
                sp.GetRequiredService<IMetaConfig>(),
                sp.GetRequiredService<ILaneFiles>(),
                sp.GetRequiredService<ILanePane>()))
            .AddScoped<ITeamCatalog>(sp =>
                new FileTeamCatalog(settings.Layout, sp.GetRequiredService<ISessionDirectory>(), sp.GetRequiredService<JsonSerializerOptions>(),
                    sp.GetRequiredService<TimeProvider>()))
            .AddHostAdapters(HostPlatform.Current, settings.StateDirectory, settings.HeavyLock)
            .AddSingleton<IBuildInfo, AssemblyBuildInfo>()
            .AddSingleton<IInstalledBinaries>(new DirectoryInstalledBinaries(Path.Combine(Path.GetDirectoryName(settings.Layout.MetaRoot)
                ?? settings.Layout.MetaRoot,
                "bin", "cs", "current", "inputs")))
            .AddSingleton<IHeavyReserve>(new FileHeavyReserve(settings.StateDirectory))
            .AddSingleton<ILogFiles, FileLogFiles>()
            .AddSingleton<IWorktreeFiles>(_ => new DirectoryWorktreeFiles(environment))
            .AddSingleton<IBugfixRecords>(new FileBugfixRecords(Path.Combine(Path.GetDirectoryName(settings.Layout.MetaRoot) ?? settings.Layout.MetaRoot,
                "bugfix")))
            .AddHookFiles(Path.GetDirectoryName(settings.Layout.MetaRoot) ?? settings.Layout.MetaRoot, environment)
            .AddSingleton<IDelay>(sp => new ClockDelay(sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<ICommandRunner, SystemCommandRunner>()
            .AddSingleton<IWaiterLauncher, DetachedWaiterLauncher>()
            .AddScoped<IRunningLog>(sp => new AppendRunningLog(async cancellationToken =>
            {
                var config = await sp.GetRequiredService<IMetaConfig>().Load(cancellationToken).ConfigureAwait(false);
                return config.IsSuccess && config.Value.Log is { Length: > 0 } log ? log : Path.Combine(settings.StateDirectory, DefaultLogFile);
            }));
    }

    private static IServiceCollection AddSqliteStores(this IServiceCollection services) => services
        .AddScoped<IMessageStore, SqliteMessageStore>()
        .AddScoped<ILaneStore, SqliteLaneStore>()
        .AddScoped<IOwnerStore, SqliteOwnerStore>()
        .AddScoped<IGateStore, SqliteGateStore>()
        .AddScoped<IKeyValueStore, SqliteKeyValueStore>()
        .AddScoped<IBoardStore, SqliteBoardStore>()
        .AddScoped<ILaneMail, SqliteLaneMail>()
        .AddScoped<IMetaEventStore, SqliteMetaEventStore>();

    // Codex's own files, read-only: its session rollouts and its model list.
    private static IServiceCollection AddCodexFiles(this IServiceCollection services, string home) =>
        services
            .AddSingleton<ICodexRollouts>(new CodexSessionRollouts(Path.Combine(home, ".codex", "sessions")))
            .AddSingleton<ICodexModels>(new CodexModelsCache(Path.Combine(home, ".codex", "models_cache.json")));

    // What the hooks leave under the state directory, read-only: the retry guard's state and the hook cost records; plus the hook
    // budgets and the budget check's own files under meta/hook-costs (issue 4256).
    private static IServiceCollection AddHookFiles(this IServiceCollection services, string root, Func<string, string?> environment) =>
        services
            .AddSingleton<IRetryGuardFiles>(new FileRetryGuardFiles(Path.Combine(root, "retry-guard"), Path.Combine(root, "problem-feed")))
            .AddSingleton<IHookCostFiles>(new DirectoryHookCostFiles(Path.Combine(root, "hook-costs")))
            .AddSingleton<IHookBudgetStore>(new FileHookBudgetStore(root, environment));
}
