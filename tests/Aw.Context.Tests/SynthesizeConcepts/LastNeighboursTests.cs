using Aw.Context.Features;
using Aw.Context.Features.SyncSources;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Context.Tests.SynthesizeConcepts;

/// <summary>Each run of the service has its own scope, so the lists must outlive one, or every run would compare all records again.</summary>
[Trait("Lane", "unit")]
public sealed class LastNeighboursTests
{
    [Fact]
    public void Two_scopes_share_the_lists_of_the_last_grouping()
    {
        using var provider = new ServiceCollection().AddContextFeatures().BuildServiceProvider();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        Assert.Same(first.ServiceProvider.GetRequiredService<LastNeighbours>(), second.ServiceProvider.GetRequiredService<LastNeighbours>());
    }
}
