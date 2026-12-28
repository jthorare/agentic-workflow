using System.Globalization;
using Aw.Context.Core.Audience;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Records;
using Aw.Context.Tests.QueryContext;

namespace Aw.Context.Tests.OpenPulls;

/// <summary>
/// IContextPulls.StoredPulls over a record store: the stored PR of each key asked for, in the state the source last stored, so a caller can tell "closed" (a Closed or Merged record)
/// from "not known" (no record). Sindri's closed-PR sweep reads it (PR #4982 review round 1).
/// </summary>
[Trait("Lane", "unit")]
public sealed class StoredPullsTests
{
    private static readonly AudienceKey _acme = AudienceKey.From("repo:acme/api");
    private static readonly AudienceKey _other = AudienceKey.From("repo:other/web");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static RecordKey Key(int number) => RecordKey.From(string.Create(CultureInfo.InvariantCulture, $"github:pr/acme/api/{number}"));

    private static RecordWrite Pr(int number, RecordState state, AudienceKey? audience = null) =>
        RecordSamples.Write(RecordSamples.Record(Key(number).Value, source: RecordSamples.Github) with { Kind = RecordKind.Pr, State = state, Audience = audience ?? _acme }, "body");

    private static async Task<(string Key, RecordState? State)[]> Read(FakeRecordStore store, params RecordKey[] keys)
    {
        var pulls = await Engines.Over(new FixedSourceCatalog(), records: store).StoredPulls(keys, new AudienceScope(new HashSet<AudienceKey> { _acme }), Ct);
        Assert.True(pulls.IsSuccess, pulls.IsError ? pulls.Error.Message : null);
        return [.. pulls.Value.Select(static r => (r.Key.Value, r.State))];
    }

    [Fact]
    public async Task Each_key_with_a_stored_PR_comes_back_in_its_stored_state_and_a_key_with_no_record_is_left_out()
    {
        var store = new FakeRecordStore();
        _ = await store.Commit(RecordSamples.Batch(RecordSamples.Github, 1, Pr(1, RecordState.Open), Pr(2, RecordState.Draft), Pr(3, RecordState.Closed), Pr(4, RecordState.Merged), Pr(5, RecordState.Closed)), Ct);

        var read = await Read(store, Key(4), Key(3), Key(99), Key(1), Key(2), Key(4));

        (string, RecordState?)[] expected = [("github:pr/acme/api/4", RecordState.Merged), ("github:pr/acme/api/3", RecordState.Closed), ("github:pr/acme/api/1", RecordState.Open), ("github:pr/acme/api/2", RecordState.Draft)];
        Assert.Equal(expected, read);   // in the order asked, a key asked twice once, #99 (never stored) and #5 (not asked) absent
    }

    [Fact]
    public async Task The_keys_are_read_in_one_call()
    {
        var inner = new FakeRecordStore();
        _ = await inner.Commit(RecordSamples.Batch(RecordSamples.Github, 1, Pr(1, RecordState.Merged), Pr(2, RecordState.Closed)), Ct);
        var store = new CountingRecordStore(inner);

        var pulls = await Engines.Over(new FixedSourceCatalog(), records: store).StoredPulls([Key(1), Key(2), Key(99)], new AudienceScope(new HashSet<AudienceKey> { _acme }), Ct);

        Assert.Equal((2, 1, 0), (pulls.Value.Count, store.Batches, store.Gets));
    }

    [Fact]
    public async Task A_record_outside_the_audience_a_removed_record_and_a_record_that_is_not_a_github_PR_are_left_out()
    {
        var store = new FakeRecordStore();
        var issue = RecordSamples.Write(RecordSamples.Record("github:issue/acme/api/8", source: RecordSamples.Github) with { State = RecordState.Closed, Audience = _acme }, "body");
        _ = await store.Commit(RecordSamples.Batch(RecordSamples.Github, 1, Pr(6, RecordState.Closed, _other), Pr(7, RecordState.Closed), issue, Pr(9, RecordState.Closed)), Ct);
        _ = await store.Commit(RecordSamples.Batch(RecordSamples.Github, 2) with { Removed = [Key(7)] }, Ct);

        var read = await Read(store, Key(6), Key(7), RecordKey.From("github:issue/acme/api/8"), Key(9));

        (string, RecordState?)[] expected = [("github:pr/acme/api/9", RecordState.Closed)];
        Assert.Equal(expected, read);
    }
}
