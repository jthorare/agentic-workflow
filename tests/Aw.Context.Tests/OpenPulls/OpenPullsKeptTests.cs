using System.Globalization;
using Aw.Context.Core.Audience;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Features;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Records;
using Aw.Context.Tests.QueryContext;

namespace Aw.Context.Tests.OpenPulls;

/// <summary>
/// Sindri issue 6000: every board read and every Reviews list asks for the open pull requests, and listing them walks the record store. The records are kept while the store's
/// stamps stay the same. The tests count the store's listings across requests (one engine per request, one keeper for the process).
/// </summary>
[Trait("Lane", "unit")]
public sealed class OpenPullsKeptTests
{
    private static readonly AudienceKey _acme = AudienceKey.From("repo:acme/api");
    private static readonly AudienceKey _other = AudienceKey.From("repo:acme/web");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_requests_on_an_unchanged_store_list_the_records_once()
    {
        var inner = new FakeRecordStore();
        _ = await inner.Commit(RecordSamples.Batch(RecordSamples.Github, 1, Pr("api", 1, _acme), Pr("api", 2, _acme)), Ct);
        var counting = new CountingRecordStore(inner);
        var kept = new OpenPullsKept();

        var first = await Request(counting, kept).OpenPulls(Scope(_acme), Ct);
        var second = await Request(counting, kept).OpenPulls(Scope(_acme), Ct);

        Assert.Equal(1, counting.Lists);
        Assert.Equal(["github:pr/acme/api/1", "github:pr/acme/api/2"], first.Value.Select(static r => r.Key.Value), StringComparer.Ordinal);
        Assert.Equal(["github:pr/acme/api/1", "github:pr/acme/api/2"], second.Value.Select(static r => r.Key.Value), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_pull_request_committed_after_a_request_is_in_the_next_one()
    {
        var inner = new FakeRecordStore();
        _ = await inner.Commit(RecordSamples.Batch(RecordSamples.Github, 1, Pr("api", 1, _acme)), Ct);
        var counting = new CountingRecordStore(inner);
        var kept = new OpenPullsKept();
        _ = await Request(counting, kept).OpenPulls(Scope(_acme), Ct);

        _ = await inner.Commit(RecordSamples.Batch(RecordSamples.Github, 2, Pr("api", 2, _acme)), Ct);
        var next = await Request(counting, kept).OpenPulls(Scope(_acme), Ct);

        Assert.Equal(2, counting.Lists);
        Assert.Equal(["github:pr/acme/api/1", "github:pr/acme/api/2"], next.Value.Select(static r => r.Key.Value), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Each_caller_reads_only_its_audience_from_the_kept_records()
    {
        var inner = new FakeRecordStore();
        _ = await inner.Commit(RecordSamples.Batch(RecordSamples.Github, 1, Pr("api", 1, _acme), Pr("web", 2, _other)), Ct);
        var counting = new CountingRecordStore(inner);
        var kept = new OpenPullsKept();

        var acme = await Request(counting, kept).OpenPulls(Scope(_acme), Ct);
        var other = await Request(counting, kept).OpenPulls(Scope(_other), Ct);

        Assert.Equal(1, counting.Lists);
        Assert.Equal(["github:pr/acme/api/1"], acme.Value.Select(static r => r.Key.Value), StringComparer.Ordinal);
        Assert.Equal(["github:pr/acme/web/2"], other.Value.Select(static r => r.Key.Value), StringComparer.Ordinal);
    }

    private static IContextEngine Request(IRecordStore records, OpenPullsKept kept) => Engines.Over(new FixedSourceCatalog(), records: records, openPulls: kept);

    private static AudienceScope Scope(AudienceKey audience) => new(new HashSet<AudienceKey> { audience });

    private static RecordWrite Pr(string repo, int number, AudienceKey audience) =>
        RecordSamples.Write(RecordSamples.Record(string.Create(CultureInfo.InvariantCulture, $"github:pr/acme/{repo}/{number}"), source: RecordSamples.Github) with { Kind = RecordKind.Pr, State = RecordState.Open, Audience = audience }, "body");
}
