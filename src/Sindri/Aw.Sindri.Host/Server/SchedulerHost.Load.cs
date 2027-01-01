using Aw.Kernel;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;

namespace Aw.Sindri.Host.Server;

internal sealed partial class SchedulerHost
{
    /// <summary>Logs an approval that can't be read once for the stretch it keeps failing (SND-SCHED-001).</summary>
    private void NoteProblem(Error error)
    {
        if (!string.Equals(_problem, error.Message, StringComparison.Ordinal))
        {
            _problem = error.Message;
            LogRefreshFailed(log, error.Code, error.Message);
        }
    }

    // Keep one deadline across profile reloads. Only automatic maintenance waits, never an explicit run.
    private readonly DateTimeOffset _started = clock.GetUtcNow();

    private ServiceSchedule DeferMaintenance(ServiceSchedule schedule)
    {
        var seconds = schedule.Name.Value switch
        {
            "code-index-main-move" => 120,
            "context-map-refresh" => 150,
            "context-concept-scan" => 180,
            "index-sync" or "context-sync" => 210,
            "context-sync-gaps" => 300,
            "evolution" => 600,
            "index-embed" or "code-index-embed" => 240,
            "index-decisions" or "context-docs-refresh" or "context-upkeep" or "context-purge" => 270,
            _ => 0,
        };
        var earliest = _started.AddSeconds(seconds);
        return seconds > 0 && schedule.NextSlot < earliest ? schedule with { NextSlot = earliest } : schedule;
    }

    private async Task Load(LoadedProfile? profile, CancellationToken ct)
    {
        _loaded = true;
        _approved = profile;
        var schedules = ServiceSchedule.From(profile?.Profile, inputs.BuiltIns, clock.GetUtcNow(), await LastRuns(ct).ConfigureAwait(false));
        _schedules = [.. schedules.Select(DeferMaintenance)];
        inputs.Live.Publish(_schedules);
        LogSchedule(log, profile?.Hash.Abbreviated ?? "none", _schedules.Count);
    }
}
