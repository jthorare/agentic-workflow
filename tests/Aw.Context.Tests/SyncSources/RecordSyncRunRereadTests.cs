using System.Globalization;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Features.SyncSources;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Records;
using Aw.Kernel;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.SyncSources;

/// <summary>#4520: a tick asks its feed to read again the open pull requests whose 'mergeable' or head branch the store still lacks, or whose facts are over an hour old, even when their change time did not move.</summary>
[Trait("Lane", "unit")]
public sealed class RecordSyncRunRereadTests
{
    private static readonly SourceId _source = RecordSamples.Github;
    private readonly FakeRecordStore _store = new();
    private readonly FakeTimeProvider _clock = new(RecordSamples.Now);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static PullFacts Facts(bool? mergeable, string? headRef) => new(["bob"], "abc", [], mergeable, headRef);

    private static StoredRecord Pr(int number, RecordState state, PullFacts? facts, int syncedMinutesAgo = 0, RecordKind kind = RecordKind.Pr, bool blocked = false) =>
        RecordSamples.Record(string.Create(CultureInfo.InvariantCulture, $"github:pr/acme/api/{number}"), "v1", _source, blocked) with { Kind = kind, State = state, Pull = facts, SyncedAt = RecordSamples.Now.AddMinutes(-syncedMinutesAgo) };

    private async Task Seed(params StoredRecord[] records) =>
        _ = await _store.Commit(RecordSamples.Batch(_source, 1, [.. records.Select(static r => RecordSamples.Write(r, "words"))]), Ct);

    private RecordSyncRun Run(RecordFeed feed) =>
        new(feed, _store, (new FakeScrubberFactory().For([]).Value, new ContextIndexSettings()), _clock);

    [Fact]
    public async Task Only_open_pull_requests_with_an_unknown_mergeable_or_head_branch_are_read_again()
    {
        await Seed(
            Pr(1, RecordState.Open, Facts(mergeable: null, headRef: "feat/a")),
            Pr(2, RecordState.Open, Facts(mergeable: false, headRef: null)),
            Pr(3, RecordState.Open, Facts(mergeable: false, headRef: "feat/c")),
            Pr(4, RecordState.Draft, Facts(mergeable: null, headRef: null)),
            Pr(5, RecordState.Closed, Facts(mergeable: null, headRef: null)),
            Pr(6, RecordState.Open, facts: null),
            Pr(7, RecordState.Open, Facts(mergeable: null, headRef: null), kind: RecordKind.Issue));
        var feed = new RereadFeed();

        var row = await Run(feed).Execute(Ct);

        Assert.Null(row.Code);
        Assert.Equal(["github:pr/acme/api/1", "github:pr/acme/api/2", "github:pr/acme/api/6"], feed.Asked.Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_pull_request_read_again_with_the_same_version_stores_the_facts_GitHub_gave()
    {
        await Seed(Pr(1, RecordState.Open, Facts(mergeable: null, headRef: null)));
        var feed = new RereadFeed { Answer = key => Item(key, Facts(mergeable: false, headRef: "feat/a")) };

        _ = await Run(feed).Execute(Ct);

        var stored = (await _store.Get(RecordKey.From("github:pr/acme/api/1"), Ct)).Value!;
        Assert.Equal(Facts(mergeable: false, headRef: "feat/a").HeadRef, stored.Pull!.HeadRef);
        Assert.False(stored.Pull.Mergeable);
    }

    [Fact]
    public async Task One_tick_reads_again_at_most_twenty_pull_requests_the_longest_unread_first()
    {
        await Seed([.. Enumerable.Range(1, 25).Select(static n => Pr(n, RecordState.Open, Facts(mergeable: null, headRef: "b"), syncedMinutesAgo: n * 60))]);
        var feed = new RereadFeed();

        _ = await Run(feed).Execute(Ct);

        Assert.Equal(RecordSyncRun.RereadPerTick, feed.Asked.Count);
        Assert.Equal(20, RecordSyncRun.RereadPerTick);
        Assert.Equal(Enumerable.Range(6, 20).Select(static n => string.Create(CultureInfo.InvariantCulture, $"github:pr/acme/api/{n}")).Order(StringComparer.Ordinal), feed.Asked.Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_failed_read_again_is_the_ticks_code()
    {
        await Seed(Pr(1, RecordState.Open, Facts(mergeable: null, headRef: null)));
        var feed = new RereadFeed { Fail = new Error("SND-CONNECTORS-009", ErrorKind.Unavailable, "rate limited") };

        var row = await Run(feed).Execute(Ct);

        Assert.Equal("SND-CONNECTORS-009", row.Code);
    }

    [Fact]
    public async Task No_pull_request_is_asked_for_when_every_open_one_has_its_facts()
    {
        await Seed(Pr(1, RecordState.Open, Facts(mergeable: true, headRef: "feat/a")));
        var feed = new RereadFeed();

        _ = await Run(feed).Execute(Ct);

        Assert.Equal(0, feed.Calls);
    }

    [Fact]
    public async Task An_open_pull_request_with_every_fact_is_read_again_once_its_facts_are_over_an_hour_old()
    {
        await Seed(
            Pr(1, RecordState.Open, Facts(mergeable: true, headRef: "feat/a"), syncedMinutesAgo: 120),
            Pr(2, RecordState.Open, Facts(mergeable: true, headRef: "feat/b"), syncedMinutesAgo: 10));
        var feed = new RereadFeed();

        _ = await Run(feed).Execute(Ct);

        Assert.Equal(["github:pr/acme/api/1"], feed.Asked, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_blocked_pull_request_is_not_read_again_for_the_facts_it_never_keeps()
    {
        await Seed(Pr(1, RecordState.Open, facts: null, blocked: true));
        var feed = new RereadFeed();

        _ = await Run(feed).Execute(Ct);

        Assert.Equal(0, feed.Calls);
    }

    [Fact]
    public async Task A_pull_request_read_again_with_nothing_new_moves_its_sync_time_so_the_next_tick_asks_for_others_first()
    {
        await Seed(Pr(1, RecordState.Open, Facts(mergeable: null, headRef: "feat/a"), syncedMinutesAgo: 30));
        var feed = new RereadFeed { Answer = key => Item(key, Facts(mergeable: null, headRef: "feat/a")) };

        _ = await Run(feed).Execute(Ct);

        Assert.Equal(_clock.GetUtcNow(), (await _store.Get(RecordKey.From("github:pr/acme/api/1"), Ct)).Value!.SyncedAt);
    }

    [Fact]
    public async Task Twenty_one_due_keys_of_a_repo_the_feed_gives_no_record_for_do_not_keep_a_listed_repos_pull_request_from_being_asked_by_the_second_tick()
    {
        // acme/gone left the profile: its 21 records stay stored as open, the longest unread, and the feed answers none of them
        var gone = Enumerable.Range(1, 21).Select(static n => Pr(n, RecordState.Open, Facts(mergeable: true, headRef: "b"), syncedMinutesAgo: 180) with { Key = RecordKey.From(Key(n, "acme/gone")) });
        await Seed([.. gone, Pr(1, RecordState.Open, Facts(mergeable: true, headRef: "b"), syncedMinutesAgo: 120)]);
        var feed = new RereadFeed { Answer = static key => key.Value.StartsWith("github:pr/acme/api/", StringComparison.Ordinal) ? Item(key, Facts(mergeable: false, headRef: "b")) : null };

        _ = await Run(feed).Execute(Ct);
        _clock.Advance(TimeSpan.FromMinutes(5));
        var second = await Run(feed).Execute(Ct);

        Assert.Null(second.Code);
        Assert.Equal(RecordSyncRun.RereadPerTick, feed.Ticks[0].Count);
        Assert.All(feed.Ticks[0], static key => Assert.StartsWith("github:pr/acme/gone/", key, StringComparison.Ordinal));
        Assert.Equal(2, feed.Ticks[1].Count);   // the one acme/gone key the first tick had no place for, and the listed repo's
        Assert.Contains(Key(1), feed.Ticks[1], StringComparer.Ordinal);
        Assert.False((await _store.Get(RecordKey.From(Key(1)), Ct)).Value!.Pull!.Mergeable);
    }

    [Fact]
    public async Task A_read_that_failed_for_one_key_keeps_the_records_read_is_the_ticks_code_and_the_failed_key_is_not_first_on_the_next_tick()
    {
        await Seed(
            Pr(1, RecordState.Open, Facts(mergeable: null, headRef: null), syncedMinutesAgo: 30),
            Pr(2, RecordState.Open, Facts(mergeable: null, headRef: null), syncedMinutesAgo: 20),
            Pr(3, RecordState.Open, Facts(mergeable: true, headRef: "feat/c"), syncedMinutesAgo: 58));   // due on the second tick only, when its facts are over an hour old
        var feed = new RereadFeed
        {
            Answer = static key => Number(key) == 1 ? null : Item(key, Facts(mergeable: false, headRef: "feat/b")),
            Fail = new Error("AW-CONNECTORS-005", ErrorKind.Unavailable, "GitHub answered 502 for acme/api#1"),
        };

        var row = await Run(feed).Execute(Ct);
        _clock.Advance(TimeSpan.FromMinutes(5));
        _ = await Run(feed).Execute(Ct);

        Assert.Equal("AW-CONNECTORS-005", row.Code);
        Assert.Equal([Key(1), Key(2)], feed.Ticks[0], StringComparer.Ordinal);
        Assert.False((await _store.Get(RecordKey.From(Key(2)), Ct)).Value!.Pull!.Mergeable);
        Assert.Equal([Key(3), Key(1)], feed.Ticks[1], StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_key_the_feed_did_not_get_to_keeps_its_sync_time()
    {
        await Seed(
            Pr(1, RecordState.Open, Facts(mergeable: null, headRef: null), syncedMinutesAgo: 30),
            Pr(2, RecordState.Open, Facts(mergeable: null, headRef: null), syncedMinutesAgo: 20));
        var feed = new RereadFeed { Through = 1, Fail = new Error("AW-CONNECTORS-009", ErrorKind.RateLimited, "rate limited") };   // the limit stopped the read after the first key

        var row = await Run(feed).Execute(Ct);

        Assert.Equal("AW-CONNECTORS-009", row.Code);
        Assert.Equal(_clock.GetUtcNow(), (await _store.Get(RecordKey.From(Key(1)), Ct)).Value!.SyncedAt);
        Assert.Equal(RecordSamples.Now.AddMinutes(-20), (await _store.Get(RecordKey.From(Key(2)), Ct)).Value!.SyncedAt);
    }

    private static string Key(int number, string repo = "acme/api") => string.Create(CultureInfo.InvariantCulture, $"github:pr/{repo}/{number}");

    private static int Number(RecordKey key) => int.Parse(key.Value.AsSpan(key.Value.LastIndexOf('/') + 1), CultureInfo.InvariantCulture);

    private static RecordItem Item(RecordKey key, PullFacts facts) => new(
        key, RecordKind.Pr, $"Title of {key.Value}", "words", Author: null, Url: null, RecordState.Open, StateRaw: "open", CreatedAt: null,
        RecordSamples.Now, ClosedAt: null, SourceVersion.From("v1"), Links: [], Repo: null, RecordSamples.Record(key.Value).Audience, Pull: facts);

    private sealed class RereadFeed() : RecordFeed(_source)
    {
        public List<string> Asked { get; } = [];

        public List<IReadOnlyList<string>> Ticks { get; } = [];

        public int Calls => Ticks.Count;

        public Func<RecordKey, RecordItem?>? Answer { get; init; }

        public Error? Fail { get; init; }

        /// <summary>How many of the keys the feed says it went through; null for all of them.</summary>
        public int? Through { get; init; }

        public override ValueTask<Result<RecordPage>> Pull(RecordPull pull, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<RecordPage>>(new RecordPage([], [], SourceCursor.From("0"), CursorReset: false));

        public override ValueTask<RecordReread> Reread(IReadOnlyList<RecordKey> keys, CancellationToken cancellationToken)
        {
            Ticks.Add([.. keys.Select(static k => k.Value)]);
            Asked.AddRange(Ticks[^1]);
            return ValueTask.FromResult(new RecordReread([.. keys.Select(k => Answer?.Invoke(k)).OfType<RecordItem>()], Through ?? keys.Count, Fail));
        }
    }
}
