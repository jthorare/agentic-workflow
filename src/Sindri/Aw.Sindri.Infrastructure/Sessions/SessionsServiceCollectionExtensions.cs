using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Processes;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>Registers the session collector's adapters (collector spec CI-3): the catalog, the /proc table (ps and lsof on macOS), Claude's records, the hook's state files, transcripts and the snapshot.</summary>
internal static class SessionsServiceCollectionExtensions
{
    /// <summary>Adds the adapters; the roots come from launcher.json and the AW_SESSIONS_* and AW_FLEET_DIR variables.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="settings">Sindri's settings.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddSindriSessions(this IServiceCollection services, Func<string, string?> environment, SindriSettings settings)
    {
        var load = LauncherStartup.Load(environment, settings);
        var providers = load.Sessions.Providers ?? [.. load.Catalog.All.Select(static a => a.Id)];
        var procOverride = LauncherStartup.NonEmpty(environment("AW_SESSIONS_PROC_ROOT"));
        var procRoot = procOverride ?? "/proc";
        var mac = SessionSourceChoice.UsesMac(procOverride is not null, Directory.Exists(procRoot), OperatingSystem.IsMacOS(), File.Exists(MacProcessTable.Ps));
        var fleet = LauncherStartup.NonEmpty(environment("AW_FLEET_DIR")) ?? Path.Combine(settings.StateDirectory, "fleet");
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return services
            .AddSingleton<IAgentCatalog>(load.Catalog)
            .AddSingleton(LauncherStartup.Catalog(environment, settings))
            .AddSingleton(load.Sessions)
            .AddSingleton(sp =>
                mac ? MacSessionSources.Table(sp.GetRequiredService<TimeProvider>()) : new ProcProcessTable(procRoot, OwnUid.Read(),
                    sp.GetRequiredService<TimeProvider>()) as IProcessTable)
            .AddSingleton<IClaudeSessionRecords>(new ClaudeSessionRecords(load.ClaudeSessionsDirectory,
                [$"{AgentHomes.For(settings.Home, AgentId.From("claude-code"))}/sessions"]))
            .AddSingleton<IFleetStates>(new FleetStateFiles(fleet, providers, pruning: !load.Sessions.TestOverride))
            .AddSingleton(mac ? MacSessionSources.Sockets() : new UnixSockets(procRoot) as IUnixSockets)
            // one instance: the pass and the preview share its caches and marks
            .AddSingleton(provider => new TmuxCli(provider.GetRequiredService<TimeProvider>(), "tmux", TmuxCli.CallBudget))
            .AddSingleton<ITmuxServers>(static provider => provider.GetRequiredService<TmuxCli>())
            .AddSingleton<IPaneReader>(static provider => provider.GetRequiredService<TmuxCli>())
            .AddSingleton<ITeamNames>(new TeamNameFiles(settings.StateDirectory))
            .AddSingleton<ITerminalNames>(TerminalProcessNames.Embedded())
            .AddSingleton<ITranscripts>(new TranscriptFiles(home, TranscriptHomes(settings), ClaudeConfigDir(environment)))
            // the Centralized Mate's Rex host: registered here so Launch needn't name Sessions
            .AddSingleton<IMateRexHost>(_ =>
                new RexMateHost(new ProcessToolRunner(), environment,
                    label: MateSession.RexLabel + HomeScope.Suffix(settings.Home, HomeScope.DefaultIn(settings.StateDirectory))))
            // the chat with any other session (issue 7040)
            .AddSingleton<ISessionTyping>(static sp => new SessionTyping(sp.GetRequiredService<TmuxSessionHost>(), sp.GetRequiredService<IProcessTable>()))
            // the owner's messages to the Mate (issue 5668)
            .AddSingleton<IMateTerminal>(sp =>
                new MateTerminal(sp.GetRequiredService<TmuxSessionHost>(), new RexCli(new ProcessToolRunner(), environment),
                    sp.GetRequiredService<IProcessTable>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IMateStartReport>()))
            .AddSingleton<IRexSessions>(new RexCliSessions(new ProcessToolRunner(), environment))   // Open in Rex (boards spec D6)
            .AddSingleton(new RexTerminalPaneSource(new ProcessToolRunner(), environment))   // a Rex block in an embedded pane (boards spec PR 4)
            .AddSingleton<ITerminalPaneSource, DualTerminalPaneSource>()   // dual-source live wall: tmux + Rex (boards spec PR 12)
            .AddSingleton<ISessionSnapshot, SessionSnapshotStore>()
            .AddSingleton<Core.Gateway.IGatewayTokens, Gateway.InMemoryGatewayTokens>();   // the gateway endpoint's short-lived tokens
    }

    // the homes of a separate login, which a session may have written under instead of '~'
    private static List<KeyValuePair<string, string>> TranscriptHomes(SindriSettings settings) =>
    [
        KeyValuePair.Create("~/.claude", AgentHomes.For(settings.Home, AgentId.From("claude-code"))),
        KeyValuePair.Create("~/.codex", AgentHomes.For(settings.Home, AgentId.From("codex"))),
    ];

    // where the sessions this process starts write instead of '~/.claude'
    private static KeyValuePair<string, string>? ClaudeConfigDir(Func<string, string?> environment) =>
        LauncherStartup.NonEmpty(environment("CLAUDE_CONFIG_DIR")) is { } config ? KeyValuePair.Create("~/.claude", config) : null;
}
