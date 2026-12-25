using Aw.Context.Core;
using Aw.Context.Core.Concepts;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Context.Features.ImportMap;

/// <summary>
/// Imports a map file as the current version (spec Phase 3, §8.7). It is bound to the content hash the owner confirmed:
/// a file that changed since is SND-CONTEXT-034, and nothing is written on any refusal. A session is refused here
/// (SND-CONTEXT-020). The new version's concepts and glossary are built and kept after it is saved, in the background (issue 3676).
/// </summary>
internal sealed class ImportMapService(IMapFileReader reader, IGraphStore store, IScrubberFactory scrubbers, IConceptAnswerFills fills, TimeProvider clock) : IService<ImportMapRequest, MapImported>
{
    public async ValueTask<Result<MapImported>> Handle(ImportMapRequest request, CancellationToken cancellationToken)
    {
        if (request.Scope.Caller.Kind == ContextCallerKind.Session)
        {
            return ContextErrors.SessionsDisabled.With("importing a map is a human decision: a session can't import one (it may preview it)");
        }

        var file = await reader.Read(request.Path, cancellationToken).ConfigureAwait(false);
        if (file.IsError)
        {
            return file.Error;
        }

        // why: before the validator, whose messages quote keys
        if (MapKeyScreen.Refusal(file.Value.Document, request.Scope, scrubbers) is { } secret)
        {
            return secret;
        }

        var map = MapDocumentValidator.Check(file.Value.Document, KeyMigrations.Shipped);
        if (map.IsError)
        {
            return map.Error;
        }

        if (MapAccess.Maps(map.Value.Repo, request.Scope) is { } refused)
        {
            return refused;
        }

        if (!string.Equals(file.Value.Hash, request.ConfirmedHash, StringComparison.OrdinalIgnoreCase))
        {
            return ContextErrors.MapFileChanged.With(
                $"{request.Path} now hashes to {file.Value.Hash[..12]}…, not the confirmed {request.ConfirmedHash[..Math.Min(12, request.ConfirmedHash.Length)]}…; nothing was written (fix: run 'context map import' again and confirm the new hash)");
        }

        return await Save(map.Value, request.Scope, file.Value.Hash, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<MapImported>> Save(MapImport map, ContextScope scope, string hash, CancellationToken cancellationToken)
    {
        var saved = await store.SaveCurrent(map with { Ruleset = MapRuleset.Running(scope), PinHashes = MapRuleset.RunningPins(scope) }, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (saved.IsError)
        {
            return saved.Error;
        }

        fills.Start(scope);   // after the commit, outside this call
        return new MapImported(saved.Value, map.Counts, hash);
    }
}
