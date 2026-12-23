namespace Aw.Sindri.Host.Daemon;

/// <summary>Runs one system tool for the daemon installer ('launchctl', 'id') and answers how it ended. The tests pass a fake, so no test loads anything into launchd.</summary>
/// <param name="file">The tool's path.</param>
/// <param name="arguments">Its arguments.</param>
/// <param name="cancellationToken">Stops the wait.</param>
/// <returns>How it ended.</returns>
internal delegate Task<DaemonToolResult> DaemonTool(string file, IReadOnlyList<string> arguments, CancellationToken cancellationToken);
