using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Launches;

/// <summary>
/// The heartbeats of the launches this process has seen (API spec §8.1), in memory: a restart forgets them and the next heartbeat starts the clock again,
/// so a session that outlives the control plane is not ended by the restart. It also remembers which launches already reported their session id.
/// </summary>
public sealed class LaunchLiveness
{
    private readonly Lock _gate = new();
    private readonly Dictionary<LaunchId, DateTimeOffset> _last = [];
    private readonly HashSet<LaunchId> _reported = [];
    private readonly HashSet<LaunchId> _interrupting = [];
    private readonly HashSet<LaunchId> _stopping = [];
    private readonly Dictionary<LaunchId, DateTimeOffset> _returned = [];
    private DateTimeOffset? _sweptAt;

    // Shared by the scoped session handlers. Separate from the launcher's gate: Stop itself ends a session.
    internal LaunchGates Sessions { get; } = new();

    /// <summary>Records a heartbeat (or starts the clock for a launch the launcher just started).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="at">When.</param>
    public void Beat(LaunchId launch, DateTimeOffset at)
    {
        lock (_gate)
        {
            _last[launch] = at;
        }
    }

    /// <summary>When the launch last reported a heartbeat (or started), or null when this process is not tracking it.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The last heartbeat timestamp, or null.</returns>
    public DateTimeOffset? LastBeat(LaunchId launch)
    {
        lock (_gate)
        {
            return _last.TryGetValue(launch, out var at) ? at : null;
        }
    }

    /// <summary>Notes that the launch's session id was recorded.</summary>
    /// <param name="launch">The launch.</param>
    public void MarkReported(LaunchId launch)
    {
        lock (_gate)
        {
            _ = _reported.Add(launch);
        }
    }

    /// <summary>Whether the launch's session id was recorded in this process.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True after <see cref="MarkReported"/>.</returns>
    public bool IsReported(LaunchId launch)
    {
        lock (_gate)
        {
            return _reported.Contains(launch);
        }
    }

    /// <summary>Says whether Sindri is ending the launch's session because it is stopping, so its exit is recorded as interrupted.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="interrupting">False takes the mark back: the session couldn't be stopped.</param>
    public void Interrupting(LaunchId launch, bool interrupting)
    {
        lock (_gate)
        {
            _ = interrupting ? _interrupting.Add(launch) : _interrupting.Remove(launch);
        }
    }

    /// <summary>Whether the launch's session is being ended by Sindri's own stop.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True after <see cref="Interrupting"/>.</returns>
    public bool IsInterrupting(LaunchId launch)
    {
        lock (_gate)
        {
            return _interrupting.Contains(launch);
        }
    }

    /// <summary>Says whether a person is stopping the launch's agent, so its exit is recorded as stopped.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="stopping">False takes the mark back: the agent couldn't be stopped.</param>
    public void Stopping(LaunchId launch, bool stopping)
    {
        lock (_gate)
        {
            _ = stopping ? _stopping.Add(launch) : _stopping.Remove(launch);
        }
    }

    /// <summary>Who ends the launch's session now, when the agent doesn't end by itself: a person's stop says more than Sindri's own.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>Stopped, interrupted, or null when nobody ends it.</returns>
    public SessionEndReason? EndedBy(LaunchId launch)
    {
        lock (_gate)
        {
            return _stopping.Contains(launch) ? SessionEndReason.Stopped : _interrupting.Contains(launch) ? SessionEndReason.Interrupted : null;
        }
    }

    /// <summary>Forgets the launch: its session ended.</summary>
    /// <param name="launch">The launch.</param>
    public void End(LaunchId launch)
    {
        lock (_gate)
        {
            _ = _last.Remove(launch);
            _ = _reported.Remove(launch);
            _ = _interrupting.Remove(launch);
            _ = _stopping.Remove(launch);
        }
    }

    /// <summary>The launches this process is tracking: started or beating, and not ended.</summary>
    /// <returns>The launches, in no set order.</returns>
    public IReadOnlyList<LaunchId> Active()
    {
        lock (_gate)
        {
            return [.. _last.Keys];
        }
    }

    /// <summary>The launches whose last heartbeat is at least <paramref name="silence"/> old.</summary>
    /// <param name="now">The time now.</param>
    /// <param name="silence">How long without a heartbeat.</param>
    /// <returns>The silent launches, oldest silence first.</returns>
    public IReadOnlyList<LaunchId> Silent(DateTimeOffset now, TimeSpan silence)
    {
        lock (_gate)
        {
            return [.. _last.Where(l => now - l.Value >= silence).OrderBy(static l => l.Value).Select(static l => l.Key)];
        }
    }

    /// <summary>
    /// <see cref="Silent"/> for a periodic sweep that notices its own gap: when more than <paramref name="maxGap"/> passed since the last
    /// call (the machine slept, or the process was frozen) the wraps haven't had a chance to beat yet, so every launch's clock restarts
    /// and none is silent this time.
    /// </summary>
    /// <param name="now">The time now.</param>
    /// <param name="silence">How long without a heartbeat.</param>
    /// <param name="maxGap">The longest gap between sweeps that still counts as running normally.</param>
    /// <returns>The silent launches, oldest silence first.</returns>
    public IReadOnlyList<LaunchId> SilentAfterSweep(DateTimeOffset now, TimeSpan silence, TimeSpan maxGap)
    {
        lock (_gate)
        {
            var gap = _sweptAt is { } before ? now - before : TimeSpan.Zero;
            _sweptAt = now;
            if (gap > maxGap)
            {
                foreach (var launch in _last.Keys.ToList())
                {
                    _last[launch] = now;
                }

                return [];
            }

            return [.. _last.Where(l => now - l.Value >= silence).OrderBy(static l => l.Value).Select(static l => l.Key)];
        }
    }

    /// <summary>Records a heartbeat of a lost launch (issue 6385).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="at">When.</param>
    /// <returns>True for the first one since the launch was not known as returned.</returns>
    public bool Return(LaunchId launch, DateTimeOffset at)
    {
        lock (_gate)
        {
            var first = !_returned.ContainsKey(launch);
            _returned[launch] = at;
            return first;
        }
    }

    /// <summary>When a lost launch last sent a heartbeat, or null.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>The time, or null.</returns>
    public DateTimeOffset? ReturnedAt(LaunchId launch)
    {
        lock (_gate)
        {
            return _returned.TryGetValue(launch, out var at) ? at : null;
        }
    }

    /// <summary>Forgets that the launch returned.</summary>
    /// <param name="launch">The launch.</param>
    public void Left(LaunchId launch)
    {
        lock (_gate)
        {
            _ = _returned.Remove(launch);
        }
    }

    /// <summary>The returned launches with no heartbeat for <paramref name="silence"/>.</summary>
    /// <param name="now">The time now.</param>
    /// <param name="silence">How long without a heartbeat.</param>
    /// <returns>The launches, in no set order.</returns>
    public IReadOnlyList<LaunchId> ReturnedSilent(DateTimeOffset now, TimeSpan silence)
    {
        lock (_gate)
        {
            return [.. _returned.Where(l => now - l.Value >= silence).Select(static l => l.Key)];
        }
    }
}
