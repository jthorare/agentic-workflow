using Aw.Context.Core;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Records;
using Aw.Context.Core.Results;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Features.SyncSources;
using Aw.Context.Testing.Records;
using Aw.Context.Tests.Linear;
using Aw.Context.Tests.Map;
using Aw.Kernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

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

    private static MapWorld Rig(SourceId source, string key, CapturingLogger<StepFailures>? log = null) =>
        Rig(new FakeRecordFeed(source, [Item(key)]), log);

    private static MapWorld Rig(RecordFeed feed, CapturingLogger<StepFailures>? log = null) =>
        new(feeds: new FakeRecordFeedCatalog(feed), configure: log is null ? null : services => _ = services.AddSingleton<ILogger<StepFailures>>(log));

    private static ValueTask<Result<SyncReport>> Tick(MapWorld world, string settings = Linear) => world.Engine.Tick(MapWorld.HumanWith(settings), Ct);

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
    public async Task A_capped_tick_still_stores_project_updates()
    {
        var slow = new SlowFirstPage(new FakeRecordFeed(LinearSourceIds.Projects, [Item("linear:project/p1")]));
        using var world = Rig(slow);
        slow.Takes = () => world.Clock.Advance(SyncSourcesService.RunCap + TimeSpan.FromSeconds(1));
        world.ProjectUpdates.Answer = new[] { _update };

        var report = await Tick(world);

        Assert.Equal(ContextErrors.SyncCapped.Code, Assert.Single(report.Value.Sources).Code);
        Assert.Equal(_update, Assert.Single((await world.ProjectUpdateStore.ForProject(_p1, 5, Ct)).Value));
    }

    [Fact]
    public async Task A_failed_tick_makes_no_updates_fetch()
    {
        using var world = Rig(new DownFeed(LinearSourceIds.Projects));
        world.ProjectUpdates.Answer = new[] { _update };

        _ = await Tick(world);

        Assert.Equal(0, world.ProjectUpdates.Calls);
        Assert.Empty((await world.ProjectUpdateStore.ForProject(_p1, 5, Ct)).Value);
    }

    [Fact]
    public async Task The_step_does_not_run_when_linear_is_not_configured()
    {
        using var world = Rig(LinearSourceIds.Projects, "linear:project/p1");
        world.ProjectUpdates.Answer = new[] { _update };

        _ = await Tick(world, """{"sources":{}}""");

        Assert.Equal(0, world.ProjectUpdates.Calls);
    }

    [Fact]
    public async Task A_failed_read_logs_one_warning_shows_its_code_in_health_and_keeps_the_stored_updates()
    {
        var log = new CapturingLogger<StepFailures>();
        using var world = Rig(LinearSourceIds.Projects, "linear:project/p1", log);
        _ = await world.ProjectUpdateStore.Put(_update, Ct);
        world.ProjectUpdates.Answer = ContextErrors.SourceUnavailable.With("Linear is down");

        var report = await Tick(world);

        Assert.Equal(ContextErrors.SourceUnavailable.Code, Assert.Single(report.Value.Sources).Code);
        Assert.Equal(ContextErrors.SourceUnavailable.Code, (await world.Records.LastOutcome(LinearSourceIds.Projects, Ct)).Value?.Code);
        var health = Assert.Single((await world.Engine.Progress(MapWorld.HumanWith(Linear), Ct)).Value);
        Assert.Equal(ContextErrors.SourceUnavailable.Code, health.LastError);
        var line = Assert.Single(log.Lines);
        Assert.Contains(ContextErrors.SourceUnavailable.Code, line, StringComparison.Ordinal);
        _ = Assert.Single((await world.ProjectUpdateStore.ForProject(_p1, 5, Ct)).Value);
        // why: the feed itself worked, so its backoff stays clear
        Assert.Equal(0, (await world.Records.Backoff(LinearSourceIds.Projects, Ct)).Value.Failures);
    }

    [Fact]
    public async Task A_failed_write_logs_one_warning_shows_its_code_and_stops_at_the_first_failure()
    {
        var log = new CapturingLogger<StepFailures>();
        using var world = Rig(LinearSourceIds.Projects, "linear:project/p1", log);
        world.ProjectUpdates.Answer = new[] { _update, _update with { Id = ExternalId.From("u2") } };
        world.ProjectUpdateStore.PutFails = ContextErrors.SourceUnavailable.With("the store is full");

        var report = await Tick(world);

        Assert.Equal(ContextErrors.SourceUnavailable.Code, Assert.Single(report.Value.Sources).Code);
        Assert.Equal(ContextErrors.SourceUnavailable.Code, (await world.Records.LastOutcome(LinearSourceIds.Projects, Ct)).Value?.Code);
        Assert.Contains(ContextErrors.SourceUnavailable.Code, Assert.Single(log.Lines), StringComparison.Ordinal);
        Assert.Equal(0, world.ProjectUpdateStore.Puts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_purge_during_the_updates_read_leaves_nothing_of_that_read_behind(bool readFails)
    {
        using var world = Rig(LinearSourceIds.Projects, "linear:project/p1");
        world.ProjectUpdates.Answer = readFails ? ContextErrors.SourceUnavailable.With("Linear is down") : new[] { _update };
        world.ProjectUpdates.DuringRead = async () =>
            Assert.True((await world.Service<RecordFeedSync>().Exclusive(LinearSourceIds.Projects, static () => ValueTask.FromResult<Result<bool>>(true))).IsSuccess);

        var report = await Tick(world);

        Assert.Null(Assert.Single(report.Value.Sources).Code);
        Assert.Empty((await world.ProjectUpdateStore.ForProject(_p1, 5, Ct)).Value);
        Assert.Null((await world.Records.LastOutcome(LinearSourceIds.Projects, Ct)).Value?.Code);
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

    private sealed class SlowFirstPage(RecordFeed inner) : RecordFeed(inner.Source)
    {
        public Action Takes { get; set; } = static () => { };

        public override ValueTask<Result<RecordPage>> Pull(RecordPull pull, CancellationToken cancellationToken)
        {
            Takes();
            return inner.Pull(pull, cancellationToken);
        }
    }

    private sealed class DownFeed(SourceId source) : RecordFeed(source)
    {
        public override ValueTask<Result<RecordPage>> Pull(RecordPull pull, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<RecordPage>>(ContextErrors.SourceUnavailable.With("down"));
    }
}
