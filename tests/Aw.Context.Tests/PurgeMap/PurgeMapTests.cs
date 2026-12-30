using Aw.Context.Core.Engine;
using Aw.Context.Core.Map;
using Aw.Context.Tests.Map;

namespace Aw.Context.Tests.PurgeMap;

public sealed class PurgeMapTests : IDisposable
{
    private readonly MapWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Fact, Trait("Lane", "unit")]
    public async Task Purge_deletes_expired_exports_and_versions_past_the_last_100_and_keeps_the_rest()
    {
        for (var i = 0; i < MapRetention.RetainedVersions + 3; i++)
        {
            _ = await _world.ImportFixture();
        }

        _world.Clock.Advance(TimeSpan.FromDays(91));   // past the eval window: nothing a backtest reads is among the surplus
        var old = (await _world.Map.ExportMap("old.json", MapWorld.Human, MapWorld.None)).Value.Path;
        var fresh = (await _world.Map.ExportMap("fresh.json", MapWorld.Human, MapWorld.None)).Value.Path;
        _world.Exports.Touch(old, _world.Clock.GetUtcNow().AddDays(-14).AddSeconds(-1));
        _world.Exports.Touch(fresh, _world.Clock.GetUtcNow().AddDays(-14));

        var report = (await _world.Map.PurgeExpired(MapWorld.None)).Value;

        Assert.Equal(new PurgeReport(Exports: 1, Versions: 2), report);
        Assert.Equal(fresh, Assert.Single(_world.Exports.Documents.Keys));
        var versions = (await _world.Store.Versions(MapWorld.None)).Value;
        Assert.Equal(MapRetention.RetainedVersions + 1, versions.Count);
        Assert.Equal(MapRetention.RetainedVersions + 3, versions[0].Number);
        Assert.Equal(MapHealthState.Ok, (await _world.Map.CheckRetention(MapWorld.None)).Value.State);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Purge_keeps_one_version_a_day_within_the_eval_window_past_the_newest_retained()
    {
        var imports = MapRetention.RetainedVersions + 10;
        for (var i = 0; i < imports; i++)
        {
            _ = await _world.ImportFixture();
            _world.Clock.Advance(TimeSpan.FromHours(12));   // two a day, from noon
        }

        var report = (await _world.Map.PurgeExpired(MapWorld.None)).Value;

        // v1..v9 are past the newest retained; of each day's pair the later one stays: v2, v4, v6 and v8 go
        Assert.Equal(4, report.Versions);
        var kept = (await _world.Store.Versions(MapWorld.None)).Value.Select(static v => v.Number).Order();
        Assert.Equal([1, 3, 5, 7, .. Enumerable.Range(9, imports - 8)], kept);
        Assert.Equal(MapHealthState.Ok, (await _world.Map.CheckRetention(MapWorld.None)).Value.State);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Purge_drops_versions_whose_successor_is_older_than_the_eval_window_once_past_the_retained_limit()
    {
        for (var i = 0; i < MapRetention.RetainedVersions + 10; i++)
        {
            _ = await _world.ImportFixture();
            if (i < 30)
            {
                _world.Clock.Advance(TimeSpan.FromDays(1));   // each surplus import is a day apart
            }
        }

        _world.Clock.Advance(TimeSpan.FromDays(80));   // total 100d: v1..v9 were replaced more than 90 days ago, v10 and later within the window

        var report = (await _world.Map.PurgeExpired(MapWorld.None)).Value;

        Assert.Equal(9, report.Versions);
        Assert.Equal(MapRetention.RetainedVersions + 10 - 9, (await _world.Store.Versions(MapWorld.None)).Value.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Purge_keeps_a_surplus_version_whose_successor_is_inside_the_window_however_old_the_version_itself_is()
    {
        _ = await _world.ImportFixture();   // v1, created today
        _world.Clock.Advance(TimeSpan.FromDays(100));
        for (var i = 0; i < MapRetention.RetainedVersions + 2; i++)
        {
            _ = await _world.ImportFixture();   // v2.. within a minute of each other
        }

        _world.Clock.Advance(TimeSpan.FromDays(10));   // v1 is 110 days old but was current until v2, 10 days ago: a backtest of an issue from those days reads it

        var report = (await _world.Map.PurgeExpired(MapWorld.None)).Value;

        // v2 was replaced within a minute, on the same day, so only it goes; v1 was current for 100 days and stays
        Assert.Equal(1, report.Versions);
        Assert.Contains((await _world.Store.Versions(MapWorld.None)).Value, static v => v.Number == 1);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Retention_health_ok_text_does_not_claim_a_fixed_number_of_versions_when_the_eval_window_keeps_more()
    {
        for (var i = 0; i < MapRetention.RetainedVersions + 10; i++)
        {
            _ = await _world.ImportFixture();
            _world.Clock.Advance(TimeSpan.FromDays(1));
        }

        var health = (await _world.Map.CheckRetention(MapWorld.None)).Value;

        Assert.Equal(MapHealthState.Ok, health.State);
        Assert.DoesNotContain("at most 10", health.Detail, StringComparison.Ordinal);   // every version is kept: one a day inside the window
        Assert.Contains("90-day", health.Detail, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Purge_thins_many_same_day_publishes_to_one_per_earlier_day_and_is_idempotent()
    {
        for (var day = 0; day < 3; day++)
        {
            for (var i = 0; i < 6; i++)
            {
                _ = await _world.ImportFixture();
                _world.Clock.Advance(TimeSpan.FromHours(1));
            }

            if (day < 2)
            {
                _world.Clock.Advance(TimeSpan.FromHours(18));
            }
        }

        // 18 versions across 3 UTC days: v18 current, v8..v17 newest 10 retained; day 1 keeps v6 (v1..v5 go), day 2 has v7 replaced same day by v8 (v7 goes)
        var first = (await _world.Map.PurgeExpired(MapWorld.None)).Value;
        var second = (await _world.Map.PurgeExpired(MapWorld.None)).Value;

        Assert.Equal(6, first.Versions);
        Assert.Equal(0, second.Versions);
        var kept = (await _world.Store.Versions(MapWorld.None)).Value.Select(static v => v.Number).Order();
        Assert.Equal([6, .. Enumerable.Range(8, 11)], kept);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Purge_keeps_no_extra_daily_version_for_a_day_already_in_the_newest_retained()
    {
        var day2 = new DateTimeOffset(2026, 8, 2, 1, 0, 0, TimeSpan.Zero);
        await ImportHourly(day2, 5);                 // v1..v5: morning surplus on Day 2
        await ImportHourly(day2.AddHours(12), 5);    // v6..v10: afternoon newest-10 on Day 2
        await ImportHourly(day2.AddDays(1), 6);      // v11..v15 newest-10 on Day 3, v16 current

        var beforeRetained = (await _world.Store.Versions(MapWorld.None)).Value.Where(static v => v.Status == MapVersionStatus.Retained).ToList();
        var newestDates = beforeRetained.OrderByDescending(static v => v.Number).Take(MapRetention.RetainedVersions).Select(static v => v.Created.UtcDateTime.Date).ToHashSet();
        var earlierDistinctUtcDays = beforeRetained.Select(static v => v.Created.UtcDateTime.Date).Where(d => !newestDates.Contains(d)).Distinct().Count();

        var report = (await _world.Map.PurgeExpired(MapWorld.None)).Value;

        Assert.Equal(0, earlierDistinctUtcDays);
        Assert.Equal(5, report.Versions);
        var after = (await _world.Store.Versions(MapWorld.None)).Value;
        var retained = after.Where(static v => v.Status == MapVersionStatus.Retained).ToList();
        Assert.Equal(MapRetention.RetainedVersions, retained.Count);
        Assert.True(retained.Count <= MapRetention.RetainedVersions + earlierDistinctUtcDays);
        Assert.Equal([.. Enumerable.Range(6, 11)], after.Select(static v => v.Number).Order());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Purge_drops_versions_outside_90_day_window_and_preserves_version_needed_for_as_of_read_inside_window()
    {
        var day0 = new DateTimeOffset(2026, 8, 2, 1, 0, 0, TimeSpan.Zero);
        await ImportHourly(day0, 2);                                               // v1, v2 (Day 0): replaced on Day 5, outside 90-day window
        await ImportHourly(day0.AddDays(5), 2);                                    // v3 replaced same day; v4 stays current until Day 20
        var asOfInsideWindow = day0.AddDays(15);                                   // Day 15 (85 days before now): inside 90-day eval window
        await ImportHourly(day0.AddDays(20), 2);                                   // v5 replaced same day; v6 is Day 20's daily version
        await ImportHourly(day0.AddDays(100), MapRetention.RetainedVersions + 1);  // Day 100 (now): v7..v16 newest 10 retained, v17 current

        var first = (await _world.Map.PurgeExpired(MapWorld.None)).Value;
        var second = (await _world.Map.PurgeExpired(MapWorld.None)).Value;

        Assert.Equal(4, first.Versions);
        Assert.Equal(0, second.Versions);
        var kept = (await _world.Store.Versions(MapWorld.None)).Value;
        Assert.Equal([4, 6, .. Enumerable.Range(7, MapRetention.RetainedVersions + 1)], kept.Select(static v => v.Number).Order());

        var asOf = kept
            .Where(v => v.Status is MapVersionStatus.Current or MapVersionStatus.Retained && v.Created <= asOfInsideWindow)
            .OrderByDescending(static v => v.Number)
            .FirstOrDefault();
        Assert.NotNull(asOf);
        Assert.Equal(4, asOf.Number);
        Assert.True(asOfInsideWindow >= _world.Clock.GetUtcNow() - MapRetention.EvalWindow);
        var graph = await _world.Store.Read(asOf.Number, MapWorld.None);
        Assert.True(graph.IsSuccess, graph.IsError ? graph.Error.Message : null);
        Assert.NotEmpty(graph.Value.Nodes);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Purge_deletes_long_lived_versions_whose_successors_predate_the_90_day_window()
    {
        var day0 = new DateTimeOffset(2026, 8, 2, 12, 0, 0, TimeSpan.Zero);
        await ImportHourly(day0, 1);                                    // v1: current 50d (200d..150d ago), successor v2 predates 90d window -> deleted
        await ImportHourly(day0.AddDays(50), 1);                        // v2: current 50d (150d..100d ago), successor v3 predates 90d window -> deleted
        await ImportHourly(day0.AddDays(100), 1);                       // v3: current 20d (100d..80d ago), successor v4 is inside 90d window -> kept
        await ImportHourly(day0.AddDays(120), 1);                       // v4: 80d ago, oldest of newest 10 retained -> kept
        await ImportHourly(day0.AddDays(200), MapRetention.RetainedVersions);  // v5..v13 newest retained + v14 current (today)

        var first = (await _world.Map.PurgeExpired(MapWorld.None)).Value;
        var second = (await _world.Map.PurgeExpired(MapWorld.None)).Value;

        Assert.Equal(2, first.Versions);
        Assert.Equal(0, second.Versions);
        var kept = (await _world.Store.Versions(MapWorld.None)).Value.Select(static v => v.Number).Order().ToList();
        Assert.DoesNotContain(1, kept);
        Assert.DoesNotContain(2, kept);
        Assert.Contains(3, kept);
        Assert.Equal([.. Enumerable.Range(3, MapRetention.RetainedVersions + 2)], kept);
    }

    private async Task ImportHourly(DateTimeOffset start, int count)
    {
        _world.Clock.SetUtcNow(start);
        for (var i = 0; i < count; i++)
        {
            _ = await _world.ImportFixture();
            _world.Clock.Advance(TimeSpan.FromHours(1));
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void Excess_versions_bounds_a_100_day_burst_history_and_respects_utc_day_boundaries()
    {
        var day0 = new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero);
        var repo = ContextRepoName.From("demo");
        TimeSpan[] burst = [TimeSpan.Zero, TimeSpan.FromHours(8), TimeSpan.FromHours(16), new(23, 59, 59)];
        var versions = new List<MapVersion>();
        for (var day = 0; day <= 100; day++)
        {
            var offsets = day == 51 ? [TimeSpan.Zero] : burst;
            foreach (var offset in offsets)
            {
                versions.Add(new MapVersion(versions.Count + 1, repo, Commit: null, KeyVersion: 1, day0.AddDays(day).Add(offset), MapVersionStatus.Retained));
            }
        }

        versions[^1] = versions[^1] with { Status = MapVersionStatus.Current };
        var now = versions[^1].Created;

        var excess = MapRetention.ExcessVersions(versions, now).ToHashSet();
        var remaining = versions.Where(v => !excess.Contains(v.Number)).ToList();
        var retained = remaining.Where(static v => v.Status == MapVersionStatus.Retained).ToList();
        var newestDays = remaining.Where(static v => v.Status == MapVersionStatus.Current)
            .Concat(retained.OrderByDescending(static v => v.Number).Take(MapRetention.RetainedVersions))
            .Select(static v => DateOnly.FromDateTime(v.Created.UtcDateTime))
            .ToHashSet();
        var surplus = retained.OrderByDescending(static v => v.Number).Skip(MapRetention.RetainedVersions).ToList();

        Assert.True(retained.Count <= MapRetention.RetainedVersions + 90);
        Assert.Equal(surplus.Count, surplus.Select(static v => DateOnly.FromDateTime(v.Created.UtcDateTime)).Distinct().Count());
        Assert.All(surplus, v => Assert.DoesNotContain(DateOnly.FromDateTime(v.Created.UtcDateTime), newestDays));
        Assert.Contains(versions.Single(v => v.Created == day0.AddDays(98)).Number, excess);
        Assert.DoesNotContain(remaining, v => v.Created < now - MapRetention.EvalWindow);
        Assert.Contains(remaining, v => v.Created == day0.AddDays(50).Add(new TimeSpan(23, 59, 59)));
        Assert.Contains(remaining, v => v.Created == day0.AddDays(51));
        Assert.Equal(3, versions.Count(v => DateOnly.FromDateTime(v.Created.UtcDateTime) == DateOnly.FromDateTime(day0.AddDays(50).UtcDateTime) && excess.Contains(v.Number)));
        Assert.Empty(MapRetention.ExcessVersions(remaining, now));
    }

    [Fact, Trait("Lane", "unit")]
    public void Excess_versions_keeps_boundary_version_across_window_start_when_successor_shares_same_utc_day()
    {
        var repo = ContextRepoName.From("demo");
        var now = new DateTimeOffset(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);
        var versions = new List<MapVersion>
        {
            new(1, repo, Commit: null, KeyVersion: 1, new DateTimeOffset(2026, 7, 11, 20, 0, 0, TimeSpan.Zero), MapVersionStatus.Retained),
            new(2, repo, Commit: null, KeyVersion: 1, new DateTimeOffset(2026, 7, 12, 8, 0, 0, TimeSpan.Zero), MapVersionStatus.Retained),
            new(3, repo, Commit: null, KeyVersion: 1, new DateTimeOffset(2026, 7, 12, 18, 0, 0, TimeSpan.Zero), MapVersionStatus.Retained),
        };
        for (var n = 4; n <= MapRetention.RetainedVersions + 4; n++)
        {
            var status = n == MapRetention.RetainedVersions + 4 ? MapVersionStatus.Current : MapVersionStatus.Retained;
            versions.Add(new(n, repo, Commit: null, KeyVersion: 1, now.AddMinutes(-(MapRetention.RetainedVersions + 4 - n)), status));
        }

        // windowStart is 2026-07-12T12:00Z: v2 (< windowStart) -> v3 (> windowStart) straddles windowStart on the same UTC day
        var excess = MapRetention.ExcessVersions(versions, now);
        var remaining = versions.Where(v => !excess.Contains(v.Number)).ToList();
        var asOf = remaining.Where(v => v.Created <= new DateTimeOffset(2026, 7, 12, 13, 0, 0, TimeSpan.Zero)).OrderByDescending(v => v.Number).FirstOrDefault();

        Assert.Equal([1], excess);
        Assert.Equal(2, asOf?.Number);
        Assert.Empty(MapRetention.ExcessVersions(remaining, now));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Purge_with_nothing_to_do_reports_zero() =>
        Assert.Equal(new PurgeReport(Exports: 0, Versions: 0), (await _world.Map.PurgeExpired(MapWorld.None)).Value);
}
