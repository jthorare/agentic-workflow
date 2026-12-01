using Aw.Context.Core.Engine;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Features.SyncSources;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Records;
using Aw.Context.Tests.OpenPulls;
using Aw.Kernel;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.SyncSources;

/// <summary>#4645: the re-read picks its keys in the store, keeps a known 'mergeable' through a null on the same head, and keeps the stored paths when the head did not move.</summary>
[Trait("Lane", "unit")]
public sealed class RecordSyncRunRereadFactsTests
{
    private const string PrKey = "github:pr/acme/api/1";
    private const string PathRef = "path:acme/api/src/a.cs";

    private static readonly SourceId _source = RecordSamples.Github;
    private readonly FakeRecordStore _inner = new();
    private readonly FakeTimeProvider _clock = new(RecordSamples.Now);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static PullFacts Facts(bool? mergeable, string head) => new(["bob"], head, [], mergeable, "feat/a");

    private async Task Seed(PullFacts facts, int syncedMinutesAgo, params RecordLink[] links)
    {
        var pr = RecordSamples.Record(PrKey, "v1", _source) with { Kind = RecordKind.Pr, State = RecordState.Open, Pull = facts, SyncedAt = RecordSamples.Now.AddMinutes(-syncedMinutesAgo), Links = links };
        _ = await _inner.Commit(RecordSamples.Batch(_source, 1, RecordSamples.Write(pr, "words")), Ct);
    }

    private RecordSyncRun Run(RecordFeed feed, IRecordStore? store = null) =>
        new(feed, store ?? _inner, (new FakeScrubberFactory().For([]).Value, new ContextIndexSettings()), _clock);

    private async Task<StoredRecord> Stored() => (await _inner.Get(RecordKey.From(PrKey), Ct)).Value!;

    [Fact]
    public async Task The_due_keys_come_from_one_store_pick_and_no_listing()
    {
        await Seed(Facts(mergeable: null, "abc"), syncedMinutesAgo: 10);
        var counting = new CountingRecordStore(_inner);
        var feed = new HeadFeed();

        _ = await Run(feed, counting).Execute(Ct);

        Assert.Equal(0, counting.Lists);
        Assert.Equal([PrKey], feed.Asked, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_null_mergeable_on_the_same_head_keeps_the_stored_value()
    {
        await Seed(Facts(mergeable: false, "abc"), syncedMinutesAgo: 120);
        var feed = new HeadFeed { Answer = static key => Item(key, Facts(mergeable: null, "abc")) };

        _ = await Run(feed).Execute(Ct);

        Assert.False((await Stored()).Pull!.Mergeable);
    }

    [Fact]
    public async Task A_null_mergeable_on_a_new_head_overwrites_the_stored_value()
    {
        await Seed(Facts(mergeable: false, "abc"), syncedMinutesAgo: 120);
        var feed = new HeadFeed { Answer = static key => Item(key, Facts(mergeable: null, "def")) };

        _ = await Run(feed).Execute(Ct);

        var pull = (await Stored()).Pull!;
        Assert.Null(pull.Mergeable);
        Assert.Equal("def", pull.HeadSha);
    }

    [Fact]
    public async Task The_feed_is_told_the_stored_head_of_each_key_and_the_stored_paths_stay_when_the_head_did_not_move()
    {
        await Seed(Facts(mergeable: false, "abc"), syncedMinutesAgo: 120, new RecordLink(PathRef, RecordLinkKind.Touches, Title: null));
        var feed = new HeadFeed { Answer = static key => Item(key, Facts(mergeable: true, "abc")) };

        _ = await Run(feed).Execute(Ct);

        Assert.Equal("abc", feed.Heads[0][RecordKey.From(PrKey)]);
        Assert.Contains(PathRef, (await Stored()).Links.Select(static l => l.ToRef), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_new_head_takes_the_paths_the_feed_read()
    {
        await Seed(Facts(mergeable: false, "abc"), syncedMinutesAgo: 120, new RecordLink(PathRef, RecordLinkKind.Touches, Title: null));
        var feed = new HeadFeed { Answer = static key => Item(key, Facts(mergeable: true, "def")) };

        _ = await Run(feed).Execute(Ct);

        Assert.DoesNotContain(PathRef, (await Stored()).Links.Select(static l => l.ToRef), StringComparer.Ordinal);
    }

    private static RecordItem Item(RecordKey key, PullFacts facts) => new(
        key, RecordKind.Pr, $"Title of {key.Value}", "words", Author: null, Url: null, RecordState.Open, StateRaw: "open", CreatedAt: null,
        RecordSamples.Now, ClosedAt: null, SourceVersion.From("v1"), Links: [], Repo: null, RecordSamples.Record(key.Value).Audience, Pull: facts);

    private sealed class HeadFeed() : RecordFeed(_source)
    {
        public List<string> Asked { get; } = [];

        public List<IReadOnlyDictionary<RecordKey, string>> Heads { get; } = [];

        public Func<RecordKey, RecordItem?>? Answer { get; init; }

        public override ValueTask<Result<RecordPage>> Pull(RecordPull pull, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<RecordPage>>(new RecordPage([], [], SourceCursor.From("0"), CursorReset: false));

        public override ValueTask<RecordReread> Reread(IReadOnlyList<RecordKey> keys, IReadOnlyDictionary<RecordKey, string> knownHeads, CancellationToken cancellationToken)
        {
            Asked.AddRange(keys.Select(static k => k.Value));
            Heads.Add(knownHeads);
            return ValueTask.FromResult(new RecordReread([.. keys.Select(k => Answer?.Invoke(k)).OfType<RecordItem>()], keys.Count, Failed: null));
        }
    }
}
