using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features;
using Aw.Sindri.Features.ContextCalls;
using Aw.Sindri.Tests.Server;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.ContextCalls;

/// <summary>The purge needs no profile entry (#7277): map history grew without bound where nobody named it.</summary>
public sealed class ContextPurgeBuiltInTests
{
    [Fact, Trait("Lane", "unit")]
    public void The_purge_is_a_registered_daily_built_in_with_its_scheduled_service()
    {
        var services = new ServiceCollection().AddContextSlices();
        var builtIns = services
            .Where(static d => d.ServiceType == typeof(BuiltInService))
            .Select(static d => d.ImplementationInstance)
            .OfType<BuiltInService>()
            .ToList();

        var builtIn = Assert.Single(
            builtIns,
            static b => string.Equals(b.Name.Value, "context-purge", StringComparison.Ordinal));
        Assert.Equal(TimeSpan.FromHours(24), builtIn.Cadence.Interval);
        Assert.Equal(ContextPurgeService.Description, builtIn.Description);
        Assert.Contains(services, static d => d.ServiceType == typeof(IScheduledService) && d.ImplementationType == typeof(ContextPurgeService));

        var now = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        var scheduled = Assert.Single(
            ServiceSchedule.From(profile: null, builtIns, now),
            static s => string.Equals(s.Name.Value, "context-purge", StringComparison.Ordinal));
        Assert.Equal(TimeSpan.FromHours(24), scheduled.Cadence.Interval);
        Assert.Equal(now, scheduled.NextSlot);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_scheduler_runs_context_purge_automatically_without_a_profile_entry()
    {
        var services = new ServiceCollection().AddContextSlices();
        var builtIn = Assert.Single(
            services
                .Where(static d => d.ServiceType == typeof(BuiltInService))
                .Select(static d => d.ImplementationInstance)
                .OfType<BuiltInService>(),
            static b => string.Equals(b.Name.Value, "context-purge", StringComparison.Ordinal));
        var engine = PurgeEngineProxy.Create();
        await using var rig = await SchedulerRig.Start([new ContextPurgeService(engine.Proxy)], [builtIn]);
        var started = rig.H.Clock.GetUtcNow();

        await rig.Begin();
        await rig.Step(269);

        Assert.Equal(0, engine.PurgeExpiredCalls);
        Assert.Equal(0, engine.EvalPurgeCalls);
        Assert.Equal(started.AddSeconds(270), rig.Live.Current![ContextPurgeService.ServiceId]);

        await rig.Step(2);

        Assert.Equal(1, engine.PurgeExpiredCalls);
        Assert.Equal(1, engine.EvalPurgeCalls);
        Assert.Equal(false, engine.LastEvalPurgeAll);
        Assert.Equal(started.AddSeconds(270) + TimeSpan.FromHours(24), rig.Live.Current[ContextPurgeService.ServiceId]);
        var recorded = Assert.Single(rig.Runs("context-purge"));
        Assert.Equal(ServiceOutcome.Ok, recorded.Outcome);
        Assert.Null(recorded.Code);
    }
}
