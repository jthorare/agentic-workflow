using System.Globalization;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Records;
using Aw.Context.Core.Results;
using Aw.Context.Features.SyncSources;
using Aw.Context.Infrastructure.ConceptSynthesis;
using Aw.Context.Infrastructure.Records;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Records;
using Aw.Context.Tests.Infrastructure;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.SynthesizeConcepts;

/// <summary>What the last finished run saw is kept in context.db, so a restarted serve doesn't group an unchanged store again.</summary>
[Trait("Lane", "integration")]
public sealed class SynthesisAcrossProcessesTests : IDisposable
{
    private readonly RecordStoreWorld _world = new();
    private readonly CountingVectorScan _scan = new();
    private readonly FakeModelPort _model = new() { Responder = _ => SynthesisRig.Json("Checkout retry", "Orders are retried.") };

    public void Dispose() => _world.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Every call has its own stores over the one file, as a new process would.
    private ValueTask<ConceptSynthesisReport> Run() =>
        new ConceptSynthesisRun(new SqliteRecordStore(_world.Database), _scan, new SqliteConceptSynthesisStore(_world.Database), _model, new FakeScrubberFactory(), new FakeTimeProvider(RecordSamples.Now), new LastNeighbours())
            .Run(new ConceptSynthesisSettings(), new LabelingSettings(), [], [], Ct);

    private async Task Add(int number)
    {
        var record = RecordSamples.Record(string.Create(CultureInfo.InvariantCulture, $"linear:issue/{number}"));
        _ = await _world.Store.Commit(RecordSamples.Batch(RecordSamples.Linear, number, RecordSamples.Write(record, "retry")), Ct);
        _ = await _world.Store.PutVectors([RecordSamples.Vector(new ChunkKey(record.Key, 0), "retry", 1f, 0.01f * number)], Ct);
    }

    [Fact]
    public async Task A_restart_does_not_group_an_unchanged_store_again()
    {
        await Add(1);
        await Add(2);
        var first = await Run();
        Assert.Equal((1, 1, null), (first.Labeled, first.Concepts, first.Code));
        var scans = _scan.Calls;

        var second = await Run();

        Assert.Equal(scans, _scan.Calls);
        Assert.Equal((1, 1, 2, 2, null), (second.Unchanged, second.Concepts, second.Covered, second.Embedded, second.Code));

        await Add(3);
        Assert.Equal(3, (await Run()).Embedded);
        Assert.True(_scan.Calls > scans);
    }
}
