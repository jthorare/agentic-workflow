using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.SweepLostSessions;

/// <summary>Removes the sign-in copies of launches the 'launches' view knows as over.</summary>
/// <param name="logins">The sources that copy a sign-in; none where there is no sandbox.</param>
/// <param name="views">Which launches have a live session.</param>
/// <param name="status">How fresh the views are.</param>
internal sealed class LoginCopySweep(IEnumerable<IModelCredentialSource> logins, ILaunchViews views, IProjectorStatus status) : ILoginCopySweep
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
    private static bool Keeps(Result<LaunchRow?> row) => row.IsError || row.Value is not { } known || known.Live || known.State == LaunchState.Requested;
}
