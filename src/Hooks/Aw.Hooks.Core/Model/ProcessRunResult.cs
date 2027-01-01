namespace Aw.Hooks.Core.Model;

/// <summary>Captured outcome of a child process execution.</summary>
/// <param name="ExitCode">Child exit code (124 on timeout, 127 if executable could not start).</param>
/// <param name="Stdout">Captured standard output.</param>
/// <param name="Stderr">Captured standard error.</param>
/// <param name="OutputBytes">Exact UTF-8 byte count written to standard output.</param>
/// <param name="ErrorBytes">Exact UTF-8 byte count written to standard error.</param>
/// <param name="TimedOut">True when terminated by watchdog timeout.</param>
public sealed record ProcessRunResult(
    int ExitCode,
    string Stdout,
    string Stderr,
    long OutputBytes,
    long ErrorBytes,
    bool TimedOut = false)
{
    /// <summary>The host interrupted the child before the hook deadline.</summary>
    public bool HostTerminated { get; init; }
}
