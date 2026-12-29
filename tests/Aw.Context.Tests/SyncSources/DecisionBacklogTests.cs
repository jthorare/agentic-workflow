using System.Globalization;
using Aw.Context.Core.Models;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Testing.Records;
using Aw.Context.Tests.Map;

namespace Aw.Context.Tests.SyncSources;

/// <summary>A backlog far larger than 'maxTokensPerSync' can cover: a run asks what the cap allows and leaves the other queued records alone, and the next run goes on from there.</summary>
[Trait("Lane", "unit")]
public sealed class DecisionBacklogTests
{
    private const int Backlog = 300;
    private const string Section = "{\"labeling\":{\"enabled\":true,\"maxTokensPerSync\":4000},\"conceptSynthesis\":{\"enabled\":false}}";

    private const string OneExtraction = "{\"labeling\":{\"enabled\":true,\"maxTokensPerSync\":900},\"conceptSynthesis\":{\"enabled\":false}}";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static RecordItem Issue(int number, DateTimeOffset now) => new(
        RecordKey.From(string.Create(CultureInfo.InvariantCulture, $"github:issue/acme/shop/{number}")), RecordKind.Issue, "Pane resize limits",
        string.Create(CultureInfo.InvariantCulture, $"Pane resize: made-up note {number} about the minimum width."), Author: null, Url: null, RecordState.Open, StateRaw: null,
        CreatedAt: null, now.AddDays(-1), ClosedAt: null, SourceVersion.From("v1"), Links: [], Repo: null, Audience: AudienceKey.From("repo:acme/shop"));

    private static async Task<List<string>> Run(MapWorld world, string section = Section)
    {
        var before = world.Model.Requests.Count;
        world.Records.ChunkReads.Clear();
        world.Intents.RecordWrites.Clear();

        var decided = await world.Engine.Decide(MapWorld.HumanWith(section), Ct);

        Assert.True(decided.IsSuccess, decided.IsError ? decided.Error.Message : null);
        return [.. world.Model.Requests.Skip(before).Where(r => r.Purpose == ModelPurpose.DecisionExtraction).Select(r => r.Prompt)];
    }

    private static async Task<int> Queued(MapWorld world) => (await world.Intents.Queued(RecordSamples.Github, Ct)).Value.Count;

    [Fact]
    public async Task After_the_cap_a_run_does_not_read_or_rewrite_the_queued_records_and_the_next_run_goes_on_where_it_stopped()
    {
        var now = DateTimeOffset.Parse("2026-08-01T12:00:00Z", CultureInfo.InvariantCulture);   // MapWorld's clock
        using var world = new MapWorld(feeds: new FakeRecordFeedCatalog(new FakeRecordFeed(RecordSamples.Github, [.. Enumerable.Range(1, Backlog).Select(n => Issue(n, now))])));
        _ = await world.ImportFixture();
        world.Model.Answer = """{"decisions":[]}""";
        _ = await world.Engine.Tick(MapWorld.HumanWith(Section), Ct);
        var first = await Run(world);
        Assert.InRange(first.Count, 1, 20);
        Assert.Equal(Backlog - first.Count, await Queued(world));

        var second = await Run(world);

        Assert.InRange(second.Count, 1, 20);
        Assert.Empty(first.Intersect(second, StringComparer.Ordinal));
        Assert.Equal(Backlog - first.Count - second.Count, await Queued(world));
        // one more read than asked: the record whose prompt no longer fits is how the run learns that the cap is spent, and it is not written
        Assert.Equal(second.Count + 1, world.Records.ChunkReads.Count);
        Assert.Equal(second.Count, world.Intents.RecordWrites.Distinct().Count());
    }

    [Fact]
    public async Task The_queued_record_that_reaches_the_cap_is_not_written_and_stays_queued()
    {
        var now = DateTimeOffset.Parse("2026-08-01T12:00:00Z", CultureInfo.InvariantCulture);
        using var world = new MapWorld(feeds: new FakeRecordFeedCatalog(new FakeRecordFeed(RecordSamples.Github, [.. Enumerable.Range(1, 3).Select(n => Issue(n, now))])));
        _ = await world.ImportFixture();
        world.Model.Answer = """{"decisions":[]}""";
        _ = await world.Engine.Tick(MapWorld.HumanWith(OneExtraction), Ct);
        _ = Assert.Single(await Run(world, OneExtraction));
        Assert.Equal(2, await Queued(world));

        _ = Assert.Single(await Run(world, OneExtraction));

        var left = Assert.Single((await world.Intents.Queued(RecordSamples.Github, Ct)).Value);
        Assert.DoesNotContain(left, world.Intents.RecordWrites);   // no CommitPage and no Requeue
        _ = Assert.Single(await Run(world, OneExtraction));   // the next run's cap reaches it
        Assert.Equal(0, await Queued(world));
    }
}
