namespace Aw.Sindri.Host.Executor;

/// <summary>
/// Where the Executor layer keeps its two files under the Sindri home. It is on only while <see cref="MarkerPath"/> exists, which
/// scripts/install-executor.sh writes and removes; without it serve opens no listener and doctor adds no row.
/// </summary>
/// <param name="Home">The Sindri home.</param>
/// <param name="Port">The HTTPS port; the stdio worker dials 4312, so only a test passes another.</param>
internal sealed record ExecutorSettings(string Home, int Port = 4312)
{
    internal string Folder => Path.Combine(Home, "executor");

    internal string MarkerPath => Path.Combine(Folder, "enabled");

    internal string SocketPath => Path.Combine(Folder, "broker.sock");

    internal bool Enabled => File.Exists(MarkerPath);
}
