using Aw.Kernel;

namespace Aw.Sindri.Core.Mate;

/// <summary>
/// Optional Rex host for the Centralized Mate: when Rex is installed and answering, the Mate runs natively as a
/// Rex terminal session (<see cref="MateSession.RexLabel"/>) so Sindri streams full 24-bit VT colors from Rex and
/// the owner can open the exact same session in Rex.app directly. When Rex is unavailable, callers fall back to tmux.
/// </summary>
public interface IMateRexHost
{
    /// <summary>Finds the live Mate Rex block, or null when Rex is unavailable or no Mate session exists.</summary>
    /// <param name="cancellationToken">Cancels the probe.</param>
    /// <returns>The live session and block ids, or null.</returns>
    public ValueTask<MateRexBlock?> Find(CancellationToken cancellationToken);

    /// <summary>Whether any Rex session carries the Mate's label, placed or not.</summary>
    /// <param name="cancellationToken">Cancels the probe.</param>
    /// <returns>True when one does; false when Rex is not installed or says it has none; null when Rex did not answer in time.</returns>
    public ValueTask<bool?> Presence(CancellationToken cancellationToken);

    /// <summary>Starts the Mate in a fresh Rex session; returns null (success) when Rex is unavailable so tmux fallback can run.</summary>
    /// <param name="workDir">The Mate working folder.</param>
    /// <param name="argv">The agent command line.</param>
    /// <param name="env">Environment variables to set in the Rex terminal.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>The created Rex block, null if Rex is unavailable, or SND-MATE-002 if Rex failed to start it.</returns>
    public ValueTask<Result<MateRexBlock?>> Start(string workDir, IReadOnlyList<string> argv, IReadOnlyDictionary<string, string> env, CancellationToken cancellationToken);

    /// <summary>Stops any existing Mate Rex session (best effort; no-op when Rex is unavailable).</summary>
    /// <param name="cancellationToken">Cancels the stop.</param>
    /// <returns>When the stop attempt finished.</returns>
    public ValueTask Stop(CancellationToken cancellationToken);
}
