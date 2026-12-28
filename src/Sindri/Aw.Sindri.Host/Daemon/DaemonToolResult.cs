namespace Aw.Sindri.Host.Daemon;

/// <summary>How a system tool ended.</summary>
/// <param name="ExitCode">Its exit code; -1 when it couldn't start.</param>
/// <param name="Output">What it wrote to stdout, trimmed.</param>
/// <param name="Error">What it wrote to stderr (or why it couldn't start), trimmed.</param>
internal sealed record DaemonToolResult(int ExitCode, string Output, string Error);
