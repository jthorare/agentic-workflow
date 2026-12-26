using Aw.Kernel;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <content>The sessions asked for a message: what is still to come and how many there were.</content>
internal sealed partial class CardAgentResume
{
    /// <summary>Whether a session that goes on with this launch's conversation was asked for and is still to come or running.</summary>
    internal async ValueTask<Result<bool>> Coming(string launch, CancellationToken cancellationToken)
    {
        var last = await views.Get<LaunchRow>(ViewNames.Launches, launch, cancellationToken).ConfigureAwait(false);
        if (last.IsError || last.Value is null)
        {
            return last.IsError ? last.Error : false;
        }

        var next = await Next(last.Value, cancellationToken).ConfigureAwait(false);
        if (next.IsError || !next.Value.Asked)
        {
            return next.IsError && !CardAgentStarts.Lost(next.Error) ? next.Error : false;
        }

        var row = await views.Get<LaunchRow>(ViewNames.Launches, next.Value.Launch.Value, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : row.Value is not { StartedProcess: true, Live: false };
    }

    /// <summary>Whether a session was asked for this long ago and none came.</summary>
    internal bool Stalled(LaunchRow? row) => row is { State: LaunchState.Requested } && old.Proof.Now - row.RequestedAt >= LaunchRules.StalledAfter;

    /// <summary>
    /// How many sessions were asked for a message since it was written, on the conversation it is aimed at, and whether the launch it is aimed at
    /// is stalled.
    /// </summary>
    internal async ValueTask<Result<(int Starts, bool Stalled)>> Spent(string launch, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var rows = listed.Value.ToDictionary(static l => l.Id.Value, StringComparer.Ordinal);
        var chain = new HashSet<string>(StringComparer.Ordinal);
        for (var at = launch; at is not null && chain.Add(at); at = rows.GetValueOrDefault(at)?.Resumes?.Value)
        {
        }

        // why: only a resume is a start here, so the agent the message was first written to never counts
        var starts = listed.Value.Count(l => l.RequestedAt >= since && l.Resumes is { } last && chain.Contains(last.Value));
        return (starts, Stalled(rows.GetValueOrDefault(launch)));
    }
}
