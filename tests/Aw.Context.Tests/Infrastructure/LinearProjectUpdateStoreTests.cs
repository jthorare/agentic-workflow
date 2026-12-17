using System.Globalization;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Infrastructure.Records;
using Aw.Context.Infrastructure.Store;

namespace Aw.Context.Tests.Infrastructure;

/// <summary>Migration 0038 and the project update store (boards spec D5): updates kept per project, newest first, and the comment table's parent column.</summary>
public sealed class LinearProjectUpdateStoreTests : IDisposable
{
    private static readonly DateTimeOffset _at = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    private readonly RecordStoreWorld _world = new();

    public void Dispose() => _world.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static LinearProjectUpdateRow Update(string id, string project, int minute, string health = "onTrack") =>
        new(ExternalId.From(id), ExternalId.From(project), health, "body " + id, ExternalId.From("user-ada"), _at.AddMinutes(minute));

    [Fact, Trait("Lane", "integration")]
    public async Task Migration_0038_adds_the_parent_column_and_the_update_table()
    {
        await _world.Migrate();

        Assert.Equal("0038", ContextDatabase.Migrations[37].Version.ToString("D4", CultureInfo.InvariantCulture));
        Assert.Equal(1, _world.Count("SELECT count(*) FROM pragma_table_info('linear_comment') WHERE name = 'parent_id'"));
        Assert.Equal(1, _world.Count("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'linear_project_update'"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_projects_updates_come_back_newest_first_and_other_projects_stay_out()
    {
        var store = new SqliteLinearProjectUpdateStore(_world.Database);
        foreach (var update in new[] { Update("u1", "p1", 1), Update("u2", "p1", 3, "atRisk"), Update("u3", "p2", 2) })
        {
            Assert.True((await store.Put(update, Ct)).IsSuccess);
        }

        var read = (await store.ForProject(ExternalId.From("p1"), 10, Ct)).Value;

        Assert.Equal("u2,u1", string.Join(',', read.Select(static u => u.Id.Value)));
        Assert.Equal("atRisk", read[0].Health);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Putting_the_same_update_twice_keeps_one_row_with_the_later_text()
    {
        var store = new SqliteLinearProjectUpdateStore(_world.Database);
        _ = await store.Put(Update("u1", "p1", 1), Ct);
        _ = await store.Put(Update("u1", "p1", 1, "offTrack") with { Body = "edited" }, Ct);

        var read = (await store.ForProject(ExternalId.From("p1"), 10, Ct)).Value;

        var only = Assert.Single(read);
        Assert.Equal(("offTrack", "edited"), (only.Health, only.Body));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_limit_caps_the_list_and_an_empty_store_answers_an_empty_list()
    {
        var store = new SqliteLinearProjectUpdateStore(_world.Database);
        Assert.Empty((await store.ForProject(ExternalId.From("p1"), 5, Ct)).Value);
        foreach (var n in Enumerable.Range(1, 4))
        {
            _ = await store.Put(Update("u" + n.ToString(CultureInfo.InvariantCulture), "p1", n), Ct);
        }

        Assert.Equal(2, (await store.ForProject(ExternalId.From("p1"), 2, Ct)).Value.Count);
    }
}
