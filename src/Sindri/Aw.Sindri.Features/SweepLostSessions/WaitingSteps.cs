using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.SweepLostSessions;

/// <summary>Not written yet (issue 6245).</summary>
internal sealed class WaitingSteps(LaunchLiveness liveness, ILaunchFiles files, IApprovedProfile profiles, TimeProvider clock, WaitingLines lines) : IWaitingSteps
{
    public ValueTask<int> Sweep(CancellationToken cancellationToken)
    {
        _ = (liveness, files, profiles, clock, lines);
        throw new NotSupportedException();
    }
}
