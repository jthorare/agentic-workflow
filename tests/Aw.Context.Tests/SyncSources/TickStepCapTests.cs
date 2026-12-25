using Aw.Context.Core.Linear;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sync;
using Aw.Context.Features.SyncSources;
using Aw.Context.Testing.Records;
using Aw.Context.Tests.Map;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aw.Context.Tests.SyncSources;

/// <summary>
/// The time cap of one feed's tick covers the steps after the pull. A cap that fires while the project updates are read, on a tick whose pull worked, must not make the tick a capped one and must not run the
/// chain of steps a second time (the second run is the one a cap that fires in the pull gets).
/// </summary>
[Trait("Lane", "unit")]
public sealed class TickStepCapTests
{
    private const string Linear = """{"sources":{"linear":{"teams":["ENG"],"token":"env:LINEAR_KEY"}}}""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_cap_that_fires_inside_the_updates_read_of_a_good_tick_leaves_the_row_clean_and_reads_once()
    {
        using var world = new MapWorld(
            feeds: new FakeRecordFeedCatalog(new FakeRecordFeed(LinearSourceIds.Projects, [])),
            configure: services => services.Replace(ServiceDescriptor.Singleton(static sp => new RecordFeedSync(
                sp.GetRequiredService<IRecordFeedCatalog>(),
                sp.GetRequiredService<IRecordStore>(),
                sp.GetRequiredService<TimeProvider>())
            {
                TickCap = TimeSpan.FromMilliseconds(150),
            })));
        world.ProjectUpdates.HangFirstRead = true;

        var report = await world.Engine.Tick(MapWorld.HumanWith(Linear), Ct);

        var row = Assert.Single(report.Value.Sources);
        Assert.Null(row.Code);
        Assert.Equal(1, world.ProjectUpdates.Calls);
        Assert.Null((await world.Records.LastOutcome(LinearSourceIds.Projects, Ct)).Value?.Code);
    }
}
