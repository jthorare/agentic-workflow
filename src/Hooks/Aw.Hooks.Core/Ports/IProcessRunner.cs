using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Core.Ports;

/// <summary>
/// Launches child processes with 'UseShellExecute = false', 'ArgumentList' (never string concatenation),
/// optional '--' end-of-options separation, and stdin piping for large payloads.
/// </summary>
public interface IProcessRunner
{
    /// <summary>Runs the requested child process and captures its streams and exit status.</summary>
    /// <param name="request">Process launch specification.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The captured process result.</returns>
    public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken);
}
