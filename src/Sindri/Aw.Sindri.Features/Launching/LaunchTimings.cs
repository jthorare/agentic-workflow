using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Launching;

/// <summary>The launcher's clock and time limits (UI spec E-1): the request's deadline, the limit on one 'ILauncher.Launch', and the time that must remain to claim a request.</summary>
/// <param name="Clock">The clock every limit is measured on.</param>
/// <param name="Deadline">A request older than this is never launched; the sweep fails it with SND-LAUNCH-007.</param>
/// <param name="LaunchLimit">One 'ILauncher.Launch' that takes longer is SND-LAUNCH-009.</param>
/// <param name="ClaimReserve">A request is claimed only while at least this much of its deadline remains, so a launch never opens a window after the deadline.</param>
internal sealed record LaunchTimings(TimeProvider Clock, TimeSpan Deadline, TimeSpan LaunchLimit, TimeSpan ClaimReserve)
{
    /// <summary>A 60 s deadline, a 30 s limit on one launch and a 30 s reserve, on <paramref name="clock"/>. A checkout of a large repo on a busy computer takes most of 10 s alone.</summary>
    /// <param name="clock">The clock.</param>
    /// <returns>The limits.</returns>
    public static LaunchTimings For(TimeProvider clock) => new(clock, LaunchRules.Deadline, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
}
