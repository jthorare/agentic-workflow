using Aw.Context.Core.Graph;
using Aw.Context.Core.Linking;
using Aw.Context.Core.Sources;
using Aw.Context.Infrastructure.Intent;
using Aw.Context.Infrastructure.Store;
using Aw.Context.Tests.Map;
using Aw.Kernel.Data;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.Linking;

/// <summary>A page that changes nothing the layer reads writes no row the layer's stamp counts, so the views built on the layer stay (issue 5852; integration, a temp home).</summary>
public sealed class IntentStampTests : IDisposable
{
    private static readonly SourceId _linear = SourceId.From("linear");
    private static readonly RecordKey _record = RecordKey.From("linear:issue/0e5a1b00-0000-4000-8000-000000000103");
    private static readonly DateTimeOffset _at = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TempHome _home = new();
    private readonly ContextDatabase _database;
    private readonly SqliteIntentStore _store;

    public IntentStampTests()
    {
        _database = new ContextDatabase(SettingsFromEnvironment.Read(_home.Environment), new FakeTimeProvider());
        _store = new SqliteIntentStore(_database);
    }

    public void Dispose()
    {
        _database.Dispose();
        _home.Dispose();
    }

    private static IntentLink Link(string target, double confidence = 1.0, string span = "ab12") => new(_record, NodeKey.From(target), LinkRule.Name, confidence, span);

    private static IntentPage Page(IReadOnlyList<IntentLink> links, int map = 1, string version = "v1", int minutes = 0) =>
        new(_linear, [new IntentRecord(_record, _linear, version, "Toggle split orientation", ["SPL-103"])], links, "c1", _at.AddMinutes(minutes)) { MapVersion = map };

    [Fact, Trait("Lane", "integration")]
    public async Task The_same_record_and_links_committed_again_leave_the_stamp()
    {
        IntentLink[] links = [Link("feature:a"), Link("feature:b")];
        var before = await Committed(Page(links));

        var after = await Committed(Page([links[1], links[0], links[0] with { Confidence = 0.1 }], minutes: 5));   // the first of a duplicate wins

        Assert.Equal(before, after);
        Assert.Equal([("feature:a", 1.0), ("feature:b", 1.0)], await Links());
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_newer_map_with_the_same_links_is_recorded_and_queued_and_leaves_the_stamp()
    {
        var before = await Committed(Page([Link("feature:a")]));

        var after = await Committed(Page([Link("feature:a")], map: 2, minutes: 5));

        Assert.Equal(before, after);
        Assert.Equal([_record], (await _store.LinkedUnder(_linear, 2, Ct)).Value);
        Assert.Equal([_record], (await _store.Queued(_linear, Ct)).Value);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("added")]
    [InlineData("removed")]
    [InlineData("all removed")]
    [InlineData("confidence")]
    [InlineData("span")]
    public async Task A_changed_link_set_is_written_and_moves_the_stamp(string change)
    {
        IntentLink[] first = [Link("feature:a"), Link("feature:b")];
        IntentLink[] next = change switch
        {
            "added" => [.. first, Link("feature:c")],
            "removed" => [first[0]],
            "all removed" => [],
            "confidence" => [first[0], Link("feature:b", confidence: 0.5)],
            _ => [first[0], Link("feature:b", span: "cd34")],
        };
        var before = await Committed(Page(first));

        var after = await Committed(Page(next, minutes: 5));

        Assert.True(after > before, "the stamp did not move");
        var read = (await _store.Layer(Ct)).Value.Links;
        Assert.Equal(next.Select(l => (l.Target.Value, l.Confidence, l.SpanHash)), read.Select(l => (l.Target.Value, l.Confidence, l.SpanHash)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_new_record_version_moves_the_stamp()
    {
        var before = await Committed(Page([Link("feature:a")]));

        var after = await Committed(Page([Link("feature:a")], version: "v2", minutes: 5));

        Assert.True(after > before, "the stamp did not move");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Links_deleted_in_between_are_written_again_and_move_the_stamp()
    {
        _ = await Committed(Page([Link("feature:a")]));
        Assert.True((await _store.ReplaceRuleLinks(_record, LinkRule.Name, [], Ct)).IsSuccess);
        var before = await Stamp();

        var after = await Committed(Page([Link("feature:a")], minutes: 5));

        Assert.True(after > before, "the stamp did not move");
        Assert.Equal([("feature:a", 1.0)], await Links());
    }

    private async Task<long> Committed(IntentPage page)
    {
        Assert.True((await _store.CommitPage(page, Ct)).IsSuccess);
        return await Stamp();
    }

    private async Task<(string, double)[]> Links() => [.. (await _store.Layer(Ct)).Value.Links.Select(l => (l.Target.Value, l.Confidence))];

    private async Task<long> Stamp()
    {
        await using var read = (await (await _database.Writable(Ct)).Value.BeginRead(Ct)).Value;
        return (await SqliteQueries.One(read, new SqlStatement("SELECT seq FROM stamp_intent"), new LongMapper(), Ct)).Value;
    }

    private sealed class LongMapper : IRowMapper<long>
    {
        public long Map(SqliteDataReader reader) => reader.GetInt64(0);
    }
}
