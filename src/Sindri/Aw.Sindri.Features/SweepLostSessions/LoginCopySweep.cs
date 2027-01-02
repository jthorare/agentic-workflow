using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.SweepLostSessions;

/// <summary>Removes the sign-in copies of launches the 'launches' view knows as over. A lost agent a person can still bring back keeps its copy.</summary>
/// <param name="logins">The sources that copy a sign-in; none where there is no sandbox.</param>
/// <param name="views">Which launches have a live session.</param>
/// <param name="status">How fresh the views are.</param>
/// <param name="clock">The time.</param>
internal sealed class LoginCopySweep(
    IEnumerable<IModelCredentialSource> logins,
    ILaunchViews views,
    IProjectorStatus status,
    TimeProvider clock) : ILoginCopySweep
{
    public async ValueTask<int> Sweep(CancellationToken cancellationToken)
    {
        var freshness = status.Current;
        if (freshness.Starting || freshness.Rebuilding || freshness.Stalled || freshness.Cursor < freshness.LedgerHead)
        {
            return 0;
        }

        var removed = 0;
        foreach (var login in logins)
        {
            var live = new HashSet<LaunchId>();
            foreach (var launch in login.Copies())
            {
                var row = await views.Get(launch, cancellationToken).ConfigureAwait(false);
                if (Keeps(row))
                {
                    _ = live.Add(launch);
                }
            }

            removed += login.SweepStale(live.Contains);
        }

        return removed;
    }

    // why: only a launch Sindri knows as over loses its copy; one still being prepared, one it doesn't know and a failed read keep it
    private bool Keeps(Result<LaunchRow?> row) =>
        row.IsError || row.Value is not { } known || known.Live || known.State == LaunchState.Requested || MayComeBack(known);

    // why: a lost agent still runs, and LaunchRevival takes it back within the lease (issue 6385)
    private bool MayComeBack(LaunchRow row) =>
        row is { Ended.Reason: SessionEndReason.Lost } && row.Step == LaunchStep.None && clock.GetUtcNow() - row.Ended.At < LaunchRules.Lease;
}
