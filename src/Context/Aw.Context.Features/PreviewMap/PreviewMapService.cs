using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Context.Features.PreviewMap;

/// <summary>Reads and checks a map file without writing: what the owner confirms by its hash.</summary>
internal sealed class PreviewMapService(IMapFileReader reader, IScrubberFactory scrubbers) : IService<PreviewMapRequest, MapFilePreview>
{
    public async ValueTask<Result<MapFilePreview>> Handle(PreviewMapRequest request, CancellationToken cancellationToken)
    {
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

        return new MapFilePreview(request.Path, map.Value.Repo, file.Value.Document.Kind, file.Value.Hash, map.Value.Counts);
    }
}
