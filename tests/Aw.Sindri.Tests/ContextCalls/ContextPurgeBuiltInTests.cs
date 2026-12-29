using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.ContextCalls;

namespace Aw.Sindri.Tests.ContextCalls;

/// <summary>The purge needs no profile entry (#7277): map history grew without bound where nobody named it.</summary>
public sealed class ContextPurgeBuiltInTests
{
    [Fact, Trait("Lane", "unit")]
    public void The_purge_runs_every_day_without_a_profile_entry()
    {
        Assert.Equal("context-purge", ContextPurgeService.BuiltIn.Name.Value);
        Assert.Equal(TimeSpan.FromHours(24), ContextPurgeService.BuiltIn.Cadence.Interval);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_entry_the_profile_names_replaces_the_built_in_one()
    {
        Assert.True(BuiltInService.Is(ContextPurgeService.ServiceId, namedByProfile: false, [ContextPurgeService.BuiltIn]));
        Assert.False(BuiltInService.Is(ContextPurgeService.ServiceId, namedByProfile: true, [ContextPurgeService.BuiltIn]));
    }
}
