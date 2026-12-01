using System.Globalization;
using Aw.Context.Core;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Xunit;

namespace Aw.Context.Testing.Records;

public abstract partial class RecordStoreContract<TStore>
{
    private static readonly TimeSpan _rereadAfter = TimeSpan.FromHours(1);

    private static string DueKey(int number) => string.Create(CultureInfo.InvariantCulture, $"github:pr/acme/api/{number}");

    private static StoredRecord DuePr(int number, PullFacts? facts, int syncedMinutesAgo, RecordState state = RecordState.Open, RecordKind kind = RecordKind.Pr, bool blocked = false, SourceId? source = null) =>
        RecordSamples.Record(DueKey(number), "v1", source ?? RecordSamples.Github, blocked) with { Kind = kind, State = state, Pull = facts, SyncedAt = RecordSamples.Now.AddMinutes(-syncedMinutesAgo) };

    private static PullFacts Due(bool? mergeable, string? headRef) => new(["bob"], "abc", [], mergeable, headRef);

    /// <summary>The keys a sync tick reads again (#4645): open, not removed, not blocked pull requests of one source with an unknown 'mergeable' or head branch or a sync time at or before the stale instant, the longest unread first, the key breaking a tie, cut to the limit.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_keys_due_for_a_reread_are_the_open_unknown_or_stale_pull_requests_oldest_sync_first_then_by_key()
    {
        var store = Create();
        StoredRecord[] seeded =
        [
            DuePr(1, Due(mergeable: null, headRef: "a"), syncedMinutesAgo: 10),
            DuePr(2, Due(mergeable: false, headRef: null), syncedMinutesAgo: 10),
            DuePr(3, Due(mergeable: false, headRef: "c"), syncedMinutesAgo: 10),
            DuePr(4, Due(mergeable: null, headRef: null), syncedMinutesAgo: 10, RecordState.Draft),
            DuePr(5, Due(mergeable: null, headRef: null), syncedMinutesAgo: 10, RecordState.Closed),
            DuePr(6, facts: null, syncedMinutesAgo: 10),
            DuePr(7, Due(mergeable: null, headRef: null), syncedMinutesAgo: 10, kind: RecordKind.Issue),
            DuePr(8, Due(mergeable: true, headRef: "b"), syncedMinutesAgo: 120),
            DuePr(9, facts: null, syncedMinutesAgo: 10, blocked: true),
            DuePr(11, facts: null, syncedMinutesAgo: 10, source: RecordSamples.Linear),
            DuePr(12, Due(mergeable: true, headRef: "b"), syncedMinutesAgo: 60),
            DuePr(13, Due(mergeable: true, headRef: "b"), syncedMinutesAgo: 59),
        ];
        foreach (var group in seeded.GroupBy(static r => r.Source))
        {
            _ = ContractCheck.Ok(_owner, await store.Commit(RecordSamples.Batch(group.Key, 1, [.. group.Select(static r => r.Blocked ? new RecordWrite(r, []) : RecordSamples.Write(r, "words"))]), CancellationToken.None));
        }

        var all = ContractCheck.Ok(_owner, await store.DueForReread(RecordSamples.Github, RecordSamples.Now - _rereadAfter, limit: 20, CancellationToken.None));
        var cut = ContractCheck.Ok(_owner, await store.DueForReread(RecordSamples.Github, RecordSamples.Now - _rereadAfter, limit: 4, CancellationToken.None));

        string[] expected = [DueKey(8), DueKey(12), DueKey(1), DueKey(2), DueKey(6)];
        ContractCheck.That(_owner, all.Select(static k => k.Value).SequenceEqual(expected, StringComparer.Ordinal), "the due keys come longest unread first, an equal sync time by key, and 'at or before' the stale instant is due");
        ContractCheck.That(_owner, cut.Select(static k => k.Value).SequenceEqual(expected.Take(4), StringComparer.Ordinal), "the limit cuts the same order");
    }

    /// <summary>A limit outside 1 to 1,000 is a refused query, not a throw (#4745): every store answers QueryInvalid.</summary>
    /// <param name="limit">The out-of-range limit.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1001)]
    public async Task A_reread_limit_outside_1_to_1000_is_QueryInvalid(int limit)
    {
        var store = Create();

        var due = await store.DueForReread(RecordSamples.Github, RecordSamples.Now - _rereadAfter, limit, CancellationToken.None);

        ContractCheck.Fails(_owner, due, ContextErrors.QueryInvalid.Code);
    }
}
