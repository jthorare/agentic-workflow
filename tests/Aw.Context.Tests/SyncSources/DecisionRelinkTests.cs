using System.Globalization;
using Aw.Context.Core;
using Aw.Context.Core.Linking;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Testing.Records;
using Aw.Context.Tests.Map;

namespace Aw.Context.Tests.SyncSources;

/// <summary>A record that waits for the model and has no links yet is still linked by a run whose pass has stopped: without links the map never shows it, and linking asks no model.</summary>
[Trait("Lane", "unit")]
public sealed class DecisionRelinkTests
{
    private const string Section = "{\"labeling\":{\"enabled\":true},\"conceptSynthesis\":{\"enabled\":false}}";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTimeOffset Now => DateTimeOffset.Parse("2026-08-01T12:00:00Z", CultureInfo.InvariantCulture);   // MapWorld's clock

    private static RecordItem Issue(int number, string text) => new(
        RecordKey.From(string.Create(CultureInfo.InvariantCulture, $"github:issue/acme/shop/{number}")), RecordKind.Issue, "Made-up issue", text, Author: null, Url: null, RecordState.Open, StateRaw: null,
        CreatedAt: null, Now.AddDays(-1), ClosedAt: null, SourceVersion.From("v1"), Links: [], Repo: null, Audience: AudienceKey.From("repo:acme/shop"));

    // The first record asks the model, which is down, so the pass has stopped when it reaches the second: that one is already queued, with no links.
    private static async Task<MapWorld> WorldWithQueued(RecordItem queued)
    {
        var world = new MapWorld(feeds: new FakeRecordFeedCatalog(new FakeRecordFeed(RecordSamples.Github, [Issue(1, "Pane resize: made-up note about the minimum width."), queued])));
        _ = await world.ImportFixture();
        world.Model.Fail = _ => ContextErrors.LabelingUnavailable.With("made-up outage");
        _ = await world.Engine.Tick(MapWorld.HumanWith(Section), Ct);
        var record = new IntentRecord(queued.Key, RecordSamples.Github, "v1", queued.Title, []);
        _ = await world.Intents.CommitPage(new IntentPage(RecordSamples.Github, [record], [], Cursor: null, Now), Ct);
        return world;
    }

    [Fact]
    public async Task A_stopped_pass_still_links_a_queued_record_that_has_no_links_and_asks_no_model_about_it()
    {
        using var world = await WorldWithQueued(Issue(2, "Pane resize: another made-up note about the minimum width."));
        var queued = RecordKey.From("github:issue/acme/shop/2");

        var decided = await world.Engine.Decide(MapWorld.HumanWith(Section), Ct);

        Assert.True(decided.IsSuccess, decided.IsError ? decided.Error.Message : null);
        Assert.Contains((await world.Intents.Layer(Ct)).Value.Links, l => l.Record == queued);
        _ = Assert.Single(world.Model.Requests);   // the first record's ask, which failed
        Assert.Contains(queued, (await world.Intents.Queued(RecordSamples.Github, Ct)).Value);
    }

    [Fact]
    public async Task A_queued_record_that_links_to_nothing_leaves_the_queue_without_a_model_call()
    {
        using var world = await WorldWithQueued(Issue(2, "Lunch is at noon."));
        var queued = RecordKey.From("github:issue/acme/shop/2");

        var decided = await world.Engine.Decide(MapWorld.HumanWith(Section), Ct);

        Assert.True(decided.IsSuccess, decided.IsError ? decided.Error.Message : null);
        _ = Assert.Single(world.Model.Requests);
        Assert.DoesNotContain(queued, (await world.Intents.Queued(RecordSamples.Github, Ct)).Value);
    }
}
