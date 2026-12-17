using Aw.Context.Core;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Records;
using Aw.Context.Core.Results;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Testing.Records;
using Aw.Context.Tests.Map;
using Aw.Kernel;

namespace Aw.Context.Tests.SyncSources;

/// <summary>
/// The index tick of the Linear projects feed also reads the project updates Linear serves and keeps each one in the project update store (issue 5041), so the project sheet
/// has them to list. The issue feed's tick keeps none.
/// </summary>
[Trait("Lane", "unit")]
public sealed class TickProjectUpdatesTests
{
    private const string Linear = """{"sources":{"linear":{"teams":["ENG"],"token":"env:LINEAR_KEY"}}}""";
    private static readonly ExternalId _p1 = ExternalId.From("p1");

    private static readonly LinearProjectUpdateRow _update = new(
        ExternalId.From("u1"), _p1, "atRisk", "Blocked on pricing", ExternalId.From("usr1"), new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static RecordItem Item(string key) => new(
        RecordKey.From(key), RecordKind.Issue, "Title", "Words of the record", Author: null, Url: null, RecordState.Open, StateRaw: null,
        CreatedAt: null, RecordSamples.Now.AddDays(-1), ClosedAt: null, SourceVersion.From("v1"), Links: [], Repo: null, Audience: AudienceKey.From("linear:team-a"));

    private static MapWorld Rig(SourceId source, string key) => new(feeds: new FakeRecordFeedCatalog(new FakeRecordFeed(source, [Item(key)])));

    private static ValueTask<Result<SyncReport>> Tick(MapWorld world) => world.Engine.Tick(MapWorld.HumanWith(Linear), Ct);

    [Fact]
    public async Task A_projects_feed_tick_stores_each_project_update_Linear_serves()
    {
        using var world = Rig(LinearSourceIds.Projects, "linear:project/p1");
        world.ProjectUpdates.Answer = new[] { _update };

        var report = await Tick(world);

        Assert.True(report.IsSuccess, report.IsError ? report.Error.Message : null);
        var stored = (await world.ProjectUpdateStore.ForProject(_p1, 5, Ct)).Value;
        Assert.Equal(_update, Assert.Single(stored));
    }

    [Fact]
    public async Task An_issues_feed_tick_stores_no_project_update()
    {
        using var world = Rig(LinearSourceIds.Issues, "linear:issue/i1");
        world.ProjectUpdates.Answer = new[] { _update };

        _ = await Tick(world);

        Assert.Empty((await world.ProjectUpdateStore.ForProject(_p1, 5, Ct)).Value);
        Assert.Equal(0, world.ProjectUpdates.Calls);
    }

    [Fact]
    public async Task A_failed_read_shows_its_code_on_the_row_and_as_the_sources_last_outcome_and_keeps_the_stored_updates()
    {
        using var world = Rig(LinearSourceIds.Projects, "linear:project/p1");
        _ = await world.ProjectUpdateStore.Put(_update, Ct);
        world.ProjectUpdates.Answer = ContextErrors.SourceUnavailable.With("Linear is down");

        var report = await Tick(world);

        Assert.Equal(ContextErrors.SourceUnavailable.Code, Assert.Single(report.Value.Sources).Code);
        Assert.Equal(ContextErrors.SourceUnavailable.Code, (await world.Records.LastOutcome(LinearSourceIds.Projects, Ct)).Value?.Code);
        _ = Assert.Single((await world.ProjectUpdateStore.ForProject(_p1, 5, Ct)).Value);
        // why: the feed itself worked, so its backoff stays clear
        Assert.Equal(0, (await world.Records.Backoff(LinearSourceIds.Projects, Ct)).Value.Failures);
    }

    [Fact]
    public async Task A_failed_write_shows_its_code_and_stops_at_the_first_failure()
    {
        using var world = Rig(LinearSourceIds.Projects, "linear:project/p1");
        world.ProjectUpdates.Answer = new[] { _update, _update with { Id = ExternalId.From("u2") } };
        world.ProjectUpdateStore.PutFails = ContextErrors.SourceUnavailable.With("the store is full");

        var report = await Tick(world);

        Assert.Equal(ContextErrors.SourceUnavailable.Code, Assert.Single(report.Value.Sources).Code);
        Assert.Equal(ContextErrors.SourceUnavailable.Code, (await world.Records.LastOutcome(LinearSourceIds.Projects, Ct)).Value?.Code);
    }

    [Fact]
    public async Task The_next_tick_that_reads_well_clears_the_code()
    {
        using var world = Rig(LinearSourceIds.Projects, "linear:project/p1");
        world.ProjectUpdates.Answer = ContextErrors.SourceUnavailable.With("Linear is down");
        _ = await Tick(world);
        world.ProjectUpdates.Answer = new[] { _update };

        var report = await Tick(world);

        Assert.Null(Assert.Single(report.Value.Sources).Code);
        Assert.Null((await world.Records.LastOutcome(LinearSourceIds.Projects, Ct)).Value?.Code);
    }
}
