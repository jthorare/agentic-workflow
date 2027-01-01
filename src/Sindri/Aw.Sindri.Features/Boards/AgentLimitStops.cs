using Aw.Kernel.Registration;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Which agents' own sessions stopped on their usage limit a short time ago (issue 5696), from the marker that a session's StopFailure hook leaves. Only Claude Code has that hook. The marker says
/// when the session stopped and not when the limit resets, and it goes with the session's next prompt or its end.
/// </summary>
/// <param name="files">The launches' marker files.</param>
/// <param name="launches">Which agent a launch runs.</param>
/// <param name="clock">The clock.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class AgentLimitStops(ILaunchSignals files, ILaunchViews launches, TimeProvider clock)
{
    // why: the marker has no reset time, and Claude Code's short window is five hours long; an older stop says nothing about now
    private static readonly TimeSpan _counts = TimeSpan.FromHours(5);

    /// <summary>Reads the stops that still count.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>When each stopped agent last hit its limit.</returns>
    internal async ValueTask<IReadOnlyDictionary<AgentId, DateTimeOffset>> Read(CancellationToken cancellationToken)
    {
        var since = clock.GetUtcNow() - _counts;
        var open = Open();
        var last = new Dictionary<AgentId, DateTimeOffset>();
        foreach (var launch in open)
        {
            if (files.TurnLimitAt(launch) is { } at && at > since && await Row(launch, cancellationToken).ConfigureAwait(false) is { } row
                && (!last.TryGetValue(row.Target, out var known) || at > known))
            {
                last[row.Target] = at;
            }
        }

        if (last.Count > 0)
        {
            await DropWorking(open, last, cancellationToken).ConfigureAwait(false);
        }

        return last;
    }

    // A turn of another session that ended well after the stop shows that the agent has usage again.
    private async ValueTask DropWorking(IReadOnlyList<LaunchId> open, Dictionary<AgentId, DateTimeOffset> last, CancellationToken cancellationToken)
    {
        var oldest = last.Values.Min();
        foreach (var launch in open)
        {
            // why: a resumed session marks a turn end when it is ready, before it has asked the model anything
            if (files.TurnEndedAt(launch) is { } ended && ended > oldest && await Row(launch, cancellationToken).ConfigureAwait(false) is { Mode: LaunchMode.Open, Resumes: null } row
                && last.TryGetValue(row.Target, out var stopped) && ended > stopped)
            {
                _ = last.Remove(row.Target);
            }
        }
    }

    private IReadOnlyList<LaunchId> Open()
    {
        try
        {
            return files.Launches();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];   // boundary: with no marker to read, the figures alone say what is left
        }
    }

    // why: a row that can't be read names no agent, and the list of agents is still worth showing
    private async ValueTask<LaunchRow?> Row(LaunchId launch, CancellationToken cancellationToken)
    {
        var read = await launches.Get(launch, cancellationToken).ConfigureAwait(false);
        return read.IsError ? null : read.Value;
    }
}
