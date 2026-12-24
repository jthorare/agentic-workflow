using Aw.Context.Core.Audience;
using Aw.Context.Core.ConceptSynthesis;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Records;
using Aw.Context.Core.Results;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Testing.Records;
using Aw.Kernel;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The reads of Context that the open-PR index makes, answered from a record store the way the engine answers them: <c language="text">OpenPulls</c> and <c language="text">StoredPulls</c> as ContextReads does,
/// <c language="text">Progress</c> as IndexSync.ProgressRow does (the stored phase, the last outcome's code and the persisted failure count). Every other call goes to the fake engine.
/// </summary>
internal sealed class StoreContext(FakeRecordStore store) : IContextPulls, IIndexSync
{
    public async ValueTask<Result<IReadOnlyList<StoredRecord>>> OpenPulls(AudienceScope audience, CancellationToken cancellationToken)
    {
        var page = await store.List(new RecordFilter(RecordSamples.Github, Kind: RecordKind.Pr, States: [RecordState.Open, RecordState.Draft]), after: null, 1000, cancellationToken);
        return page.IsError ? page.Error : page.Value.Where(r => audience.Allows(r.Audience, r.Key)).ToList();
    }

    public async ValueTask<Result<IReadOnlyList<StoredRecord>>> StoredPulls(IReadOnlyList<RecordKey> keys, AudienceScope audience, CancellationToken cancellationToken)
    {
        var pulls = new List<StoredRecord>();
        foreach (var key in keys)
        {
            if ((await store.Get(key, cancellationToken)).Value is { Kind: RecordKind.Pr, RemovedAt: null } pull && audience.Allows(pull.Audience, pull.Key))
            {
                pulls.Add(pull);
            }
        }

        return pulls;
    }

    public async ValueTask<Result<IReadOnlyList<SourceProgress>>> Progress(ContextScope scope, CancellationToken cancellationToken)
    {
        var position = await store.Position(RecordSamples.Github, cancellationToken);
        var last = (await store.LastOutcome(RecordSamples.Github, cancellationToken)).Value;
        var backoff = (await store.Backoff(RecordSamples.Github, cancellationToken)).Value;
        return new[]
        {
            SourceProgress.From(RecordSamples.Github, position.Value.Phase, last?.At, last?.Code) with { LastError = last?.Code, Failures = backoff.Failures, NextTry = backoff.NextTry },
        };
    }

    public ValueTask<Result<SyncReport>> Tick(ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<SyncReport>> Tick(ContextScope scope, SourceId source, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<DecisionReport>> Decide(ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<ConceptStatus>> ConceptStatus(ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<SourceCounts>> Counts(SourceId source, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<int>> Purge(SourceId source, CancellationToken cancellationToken) => throw new NotSupportedException();
}
