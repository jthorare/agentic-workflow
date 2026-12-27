using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Health;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;

namespace Aw.Sindri.Tests.Server;

/// <summary>Issue 6929: a run that meets a rebuild of the views is not a failed run; it waits, and runs again when the views are built, not a whole interval later.</summary>
[Lane(TestLane.Unit)]
public sealed class RebuildWaitTests
{
    private static readonly Result<ScheduledResult> _rebuilding = SindriErrors.ViewsRebuilding.With("views are rebuilding; the card wasn't checked, retry in a moment");

    private static BuiltInService Hourly => new(ServiceName.From("tidy"), new Cadence(TimeSpan.FromHours(1)));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // the first start after an update: the views are not published yet
    public async Task A_run_that_meets_a_rebuild_is_not_recorded_and_runs_again_once_the_views_are_built(bool starting)
    {
        var tidy = new ScriptedService(_rebuilding, ScriptedService.Worked);
        await using var rig = await SchedulerRig.Start([tidy], [Hourly]);
        await (starting ? rig.BeginStarting() : rig.BeginRebuild());
        await rig.Begin();

        await rig.Step(30);

        Assert.Equal(1, tidy.Runs);   // it waits: no run a second while the views are built
        Assert.Empty(rig.Runs("tidy"));
        Assert.DoesNotContain(rig.Log.Lines, static l => l.Contains("SND-SCHED-001 service 'tidy'", StringComparison.Ordinal));

        await (starting ? rig.EndStarting() : rig.EndRebuild());
        await rig.Step(3);

        Assert.Equal(2, tidy.Runs);
        Assert.Equal([ServiceOutcome.Ok], rig.Runs("tidy").Select(static r => r.Outcome));
        Assert.Equal(HealthWord.Healthy, await rig.Health("tidy"));
    }

    [Fact]
    public async Task A_run_that_fails_after_the_rebuild_is_recorded_failed()
    {
        var tidy = new ScriptedService(_rebuilding, ScriptedService.Failed);
        await using var rig = await SchedulerRig.Start([tidy], [Hourly]);
        await rig.BeginRebuild();
        await rig.Begin();
        await rig.Step(5);

        await rig.EndRebuild();
        await rig.Step(3);

        Assert.Equal([ServiceOutcome.Failed], rig.Runs("tidy").Select(static r => r.Outcome));
        Assert.Equal(HealthWord.Degraded, await rig.Health("tidy"));
    }
}
