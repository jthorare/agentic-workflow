using System.Globalization;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Models;
using Aw.Context.Core.Records;
using Aw.Context.Core.Results;
using Aw.Context.Core.Sources;
using Aw.Context.Features.SyncSources;
using Aw.Context.Testing.ConceptSynthesis;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Records;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.SynthesizeConcepts;

/// <summary>
/// The synthesis run over the fakes. Records sit on a 2-D unit circle, so the angle between two of them is their distance: records a few degrees apart are one concept, records 90 degrees apart are not.
/// </summary>
internal sealed class SynthesisRig
{
    private readonly LastNeighbours _neighbours = new();
    private int _page;

    public SynthesisRig()
    {
        Model.Responder = request => Answer?.Invoke(request) ?? Json(Name, Summary);
    }

    public FakeRecordStore Records { get; } = new();

    public FakeConceptSynthesisStore Concepts { get; } = new();

    public FakeModelPort Model { get; } = new();

    /// <summary>The vector scan, counting how often the grouper asks it.</summary>
    public CountingVectorScan Scan { get; } = new();

    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.Parse("2026-10-29T12:00:00Z", CultureInfo.InvariantCulture));

    /// <summary>The name the model gives every group, unless <see cref="Answer"/> is set.</summary>
    public string Name { get; set; } = "Checkout retry";

    /// <summary>The summary the model gives every group, unless <see cref="Answer"/> is set.</summary>
    public string Summary { get; set; } = "Orders are retried when the payment call times out.";

    /// <summary>The model's answer to a request, or null for the JSON of <see cref="Name"/> and <see cref="Summary"/>.</summary>
    public Func<ModelRequest, string>? Answer { get; set; }

    public int Asked => Model.Requests.Count(r => r.Purpose == ModelPurpose.ConceptSynthesis);

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static string Json(string name, string summary) => $$"""{"name":"{{name}}","summary":"{{summary}}"}""";

    /// <summary>Stores a record with one chunk and its vector at an angle on the circle.</summary>
    public async Task Add(string source, string key, double degrees, string? text = null, string version = "v1", string? audience = null)
    {
        var body = text ?? ("text of " + key);
        var record = await Write(source, key, body, version, audience);
        var radians = degrees * Math.PI / 180;
        _ = await Records.PutVectors([RecordSamples.Vector(new ChunkKey(record.Key, 0), body, (float)Math.Cos(radians), (float)Math.Sin(radians))], Ct);
    }

    /// <summary>Stores a record whose chunk has no vector yet.</summary>
    public async Task AddUnembedded(string source, string key) => _ = await Write(source, key, "text of " + key);

    /// <summary>Stores a record with one chunk; a vector its chunk had is kept only while the text is the same.</summary>
    public async Task<StoredRecord> Write(string source, string key, string text, string version = "v1", string? audience = null)
    {
        var record = RecordSamples.Record(key, version, SourceId.From(source));
        record = audience is null ? record : record with { Audience = AudienceKey.From(audience) };
        _ = await Records.Commit(RecordSamples.Batch(record.Source, ++_page, RecordSamples.Write(record, text)), Ct);
        return record;
    }

    /// <summary>Withholds a stored record, as the scrubber does.</summary>
    public async Task Block(string source, string key) =>
        _ = await Records.Commit(RecordSamples.Batch(SourceId.From(source), ++_page, RecordSamples.Write(RecordSamples.Record(key, "v1", SourceId.From(source), blocked: true))), Ct);

    /// <summary>Tombstones a record: the source deleted it.</summary>
    public async Task Remove(string source, string key) =>
        _ = await Records.Commit(new RecordBatch(SourceId.From(source), [], [RecordKey.From(key)], SyncPosition.Start, Clock.GetUtcNow()), Ct);

    public ValueTask<ConceptSynthesisReport> Run(int maxTokens = 50_000, ConceptSynthesisSettings? settings = null, IReadOnlyList<string>? libraryRoots = null) =>
        new ConceptSynthesisRun(Records, Scan, Concepts, Model, new FakeScrubberFactory(), Clock, _neighbours).Run(settings ?? new ConceptSynthesisSettings(), new LabelingSettings { MaxTokensPerSync = maxTokens }, [], libraryRoots ?? [], Ct);
}
