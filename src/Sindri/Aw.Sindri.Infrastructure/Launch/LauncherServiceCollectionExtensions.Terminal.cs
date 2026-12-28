using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Registers the terminal view's pane source (<see cref="LauncherServiceCollectionExtensions"/>, continued).</summary>
internal static partial class LauncherServiceCollectionExtensions
{
    private static readonly Action<ILogger, string, Exception?> _controlModeOff = LoggerMessage.Define<string>(LogLevel.Warning, new EventId(1, "TmuxControlModeOff"), "{Reason}");
    private static readonly Action<ILogger, string, Exception?> _sessionEndIncomplete = LoggerMessage.Define<string>(LogLevel.Warning, new EventId(2, "SessionEndIncomplete"), "{Reason}");

    /// <summary>The terminal WebSocket's pane locator and tmux pane source (A8, agents spec §15.7).</summary>
    private static IServiceCollection AddTerminalPanes(IServiceCollection services) => services
        .AddSingleton<IAgentProcesses>(static _ => new AgentProcesses(new OsSessionProcesses()))   // the stop of one agent (issue 7150)
        .AddSingleton<ITerminalPaneLocator>(static sp => new SnapshotTerminalPaneLocator(sp.GetRequiredService<ISessionSnapshot>(), sp.GetRequiredService<TmuxHostOptions>(), sp.GetRequiredService<IMateRexHost>()))
        .AddSingleton(static sp => new TmuxTerminalPaneSource(sp.GetRequiredService<TmuxHostOptions>(), sp.GetRequiredService<ITerminalPaneLocator>(), Warnings(sp.GetService<ILoggerFactory>())));

    private static Action<string>? SessionEndWarnings(ILoggerFactory? loggers) =>
        loggers?.CreateLogger<TmuxSessionHost>() is { } log ? message => _sessionEndIncomplete(log, message, arg3: null) : null;

    private static Action<string>? Warnings(ILoggerFactory? loggers) =>
        loggers?.CreateLogger<TmuxTerminalPaneSource>() is { } log ? message => _controlModeOff(log, message, arg3: null) : null;
}
