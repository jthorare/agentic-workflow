using Aw.Sindri.Core.Locks;

namespace Aw.Sindri.Host.Commands.SessionWrap;

/// <summary>What 'session wrap' can be given beyond its calls, launcher and clock; each is optional.</summary>
/// <param name="Hangup">Completes when wrap is told to hang up or terminate (its terminal closed); null when nothing can tell it.</param>
/// <param name="Sweep">Clears dead heavy-session slots once the session has ended; null where there is nothing to sweep.</param>
/// <param name="LocksDir">The folder <paramref name="Sweep"/> works in (&lt;state root&gt;/locks).</param>
/// <param name="SindriHome">Sindri's home, under which an end the control plane can't be told is written (<see cref="Core.Launches.LaunchEndFile"/>); null writes none.</param>
/// <param name="Confined">Whether the wrap runs in a sandbox: it sees a copy of the control record from its start, so no lease runs for it.</param>
/// <param name="Watchdog">What '--limits' watches the scope through; null where nothing can (then '--limits' refuses the start).</param>
internal sealed record WrapExtras(
    Task? Hangup = null,
    WatchdogPorts? Watchdog = null,
    IHeavyLockSweep? Sweep = null,
    string? LocksDir = null,
    string? SindriHome = null,
    bool Confined = false)
{
    /// <summary>Whether the terminal that wrap started in is closed; null where nothing can tell.</summary>
    internal Func<bool>? TerminalGone { get; init; }
}
