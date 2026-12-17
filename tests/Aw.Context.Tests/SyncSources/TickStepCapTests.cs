using Aw.Context.Core.Linear;
using Aw.Context.Features.SyncSources;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Records;
using Aw.Context.Tests.Map;
using Microsoft.Extensions.Time.Testing;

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
        var store = new FakeRecordStore();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero));
        var updates = new FakeLinearProjectUpdates { HangFirstRead = true };
        var feeds = new RecordFeedSync(new FakeRecordFeedCatalog(new FakeRecordFeed(LinearSourceIds.Projects, [])), store, clock, TimeSpan.FromMilliseconds(1500));
        var steps = new TickSteps(new StepFailures(clock, store), projectUpdates: updates, projectUpdateStore: new FakeLinearProjectUpdateStore());
        var index = new IndexSync(feeds, store, new FakeScrubberFactory(), steps: steps);

        var report = await index.Tick(MapWorld.HumanWith(Linear), Ct);

        var row = Assert.Single(report.Value.Sources);
        Assert.Null(row.Code);
        Assert.Equal(1, updates.Calls);
        Assert.Null((await store.LastOutcome(LinearSourceIds.Projects, Ct)).Value?.Code);
    }
}
